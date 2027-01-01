"""Run from the repository root with the directory of recall JSONL logs."""
import json
import math
import sys
from pathlib import Path
from statistics import mean

root = Path(sys.argv[1])
catalog = Path('src/backend/ClinicManagement.Infrastructure/AI/Knowledge/Eval')


def load(name):
    suffix = {'v1': '', 'v2': '-v2', 'v4': '-v4'}.get(name, '-v3')
    questions = json.loads((catalog / f'rag-dev-questions{suffix}.json').read_text('utf-8-sig'))
    data = {}
    for line in (root / f'{name}.jsonl').read_text('utf8').splitlines():
        r = json.loads(line)
        q = questions[r['Id']]
        assert q.get('split', name) == name
        r['medication'] = q.get('medicationUse', False)
        r['ascii'] = q['question'].isascii()
        r['target'] = q.get('docId', q.get('expectedDocId'))
        # The last ten v1 controls ask about treatment, doctors or facilities.
        outside = 'near' if name == 'v1' and r['Id'] >= 206 else 'far'
        r['kind'] = q.get('type', 'in' if r['target'] else outside)
        rows = data.setdefault(r['Mode'], {})
        assert r['Id'] not in rows
        rows[r['Id']] = r
    assert all(len(rows) == sum(q.get('split', name) == name for q in questions) for rows in data.values())
    return data


def evaluate(rows, gate=False, threshold=0):
    result = {}
    for i, r in rows.items():
        allowed = not gate or r['Gate']
        docs = r['Docs'] if allowed and (r['Evidence'] is None or r['Evidence'] >= threshold) else []
        rank = docs.index(r['target']) + 1 if r['target'] in docs else 0
        ms = (r['GateMs'] if gate else 0) + (r['Ms'] if allowed else 0)
        result[i] = (rank, not docs, ms, r['kind'])
    return result


def score(values):
    return (sum(0 < rank <= 3 for rank, *_ in values),
            math.fsum(1 / rank for rank, *_ in values if rank),
            sum(empty and kind != 'in' for _, empty, _, kind in values))


def select():
    data = load('tune')
    baseline = score(evaluate(data['Legacy']).values())
    print('Legacy', baseline)
    choices = {}
    for mode in ['Dense', 'Hybrid', 'HybridFolded']:
        trials = [(score(evaluate(data[mode], threshold=t/100).values()), t/100) for t in range(0, 121)]
        choices[mode] = max(pair for pair in trials if pair[0][2] >= baseline[2] - 1)
        print(mode, choices[mode])
    print('selected', max(choices, key=lambda m: choices[m][0]))
    return {m: pair[1] for m, pair in choices.items()}

def proportion(bits):
    n, x = len(bits), sum(bits)
    if not n:
        return '—'
    p, z = x / n, 1.95996398454
    center = (p + z*z/(2*n)) / (1 + z*z/n)
    half = z * math.sqrt(p*(1-p)/n + z*z/(4*n*n)) / (1 + z*z/n)
    return f'{x}/{n} · {100*p:.1f} [{100*max(0,center-half):.1f}–{100*min(1,center+half):.1f}]'


def paired(a, b):
    lost = sum(x and not y for x, y in zip(a, b, strict=True))
    gained = sum(y and not x for x, y in zip(a, b, strict=True))
    n = lost + gained
    p = min(1, 2 * sum(math.comb(n, k) for k in range(min(lost, gained)+1)) / 2**n)
    return f'{lost}→{gained} ({p:.4g})'


def metrics(result):
    rows = list(result.values())
    inside = [rank for rank, _, _, kind in rows if kind == 'in']
    times = sorted(ms for _, _, ms, _ in rows)
    bits = [[r == 1 for r in inside], [0 < r <= 3 for r in inside]]
    for group in ['outside', 'near', 'far']:
        bits.append([empty for _, empty, _, kind in rows if kind != 'in' and group in ('outside', kind)])
    mrr = mean(1/r if r else 0 for r in inside)
    return bits, f'{mrr:.3f}', f'{mean(times):.1f} / {times[math.ceil(.95*len(times))-1]:.1f}'


def hits(result):
    return {i for i, (r, *_) in result.items() if 0 < r <= 3}


def report():
    thresholds = select()
    for name in ['tune', 'check', 'v1', 'v2']:
        data = load(name)
        print(f'\n### {name}\n')
        for gate in [False, True]:
            print('**' + ('Gate + truy xuất' if gate else 'Truy xuất thuần') + '**\n')
            print('|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|')
            print('|---|---|---|---|---|---|---|---|')
            tests = []
            for mode in ['Legacy', 'Dense', 'Hybrid', 'HybridFolded']:
                if mode not in data:
                    continue
                rows = dict(sorted(data[mode].items()))
                threshold = thresholds.get(mode, 0) if name == 'tune' else 0
                raw = evaluate(rows, False, threshold)
                result = evaluate(rows, gate, threshold)
                bits, mrr, latency = metrics(result)
                print('|'+ '|'.join([mode, *map(proportion, bits), mrr, latency])+'|')
                if mode == 'Legacy':
                    base, original = bits, hits(raw)
                else:
                    pairs = [paired(a,b) for a,b in zip(base, bits) if a]
                    gains = hits(raw) - original
                    tests.append(f'- {mode} · ' + ', '.join(pairs) +
                                 (f'. Gate chặn {len(gains-hits(result))}/{len(gains)} hit mới.' if gate and gains else ''))
                if name == 'check' and mode == 'Dense':
                    groups = {}
                    for i, (rank, empty, _, kind) in result.items():
                        if kind != 'in' and not empty:
                            reason = 'Nhận nhầm ' + kind
                        elif kind == 'in' and not 0 < rank <= 3:
                            reason = ('Gate' if gate and not rows[i]['Gate'] else
                                      'Dưới ngưỡng' if empty else 'Sai top 3')
                        else:
                            continue
                        groups.setdefault(reason, []).append(str(i+1))
                    tests.extend(f'- {key} ({len(ids)}) · ' + ', '.join(ids) for key, ids in groups.items())
            print()
            print('\n'.join(tests)+'\n')


def cascade_report():
    for name in ['tune', 'check', 'v1', 'v2', 'v4']:
        data = load(name)
        old, new = data['Legacy'], data['Cascade']
        assert old.keys() == new.keys()
        assert all(old[i]['Gate'] == new[i]['Gate'] for i in old)
        for i, row in new.items():
            if old[i]['Docs'] or row['medication']:
                assert row['Evidence'] is None
                assert row['Chunks'] == old[i]['Chunks'] and row['Scores'] == old[i]['Scores']
        print(f'\n### {name}\n')
        print('|Nhóm|Mode|Hit@1|Hit@3|Từ chối|Gần|Xa|MRR|TB / p95 ms|')
        print('|---|---|---|---|---|---|---|---|---|')
        notes = []
        ids = sorted(old)
        groups = {'Tất cả': ids}
        if name == 'v4':
            groups['Không dấu'] = [i for i in ids if old[i]['ascii']]
            groups['Có dấu'] = [i for i in ids if not old[i]['ascii']]
        for group, subset in groups.items():
            for gate in [False, True]:
                label = group + (' + gate' if gate else '')
                for mode in ['Legacy', 'Cascade']:
                    result = evaluate({i: data[mode][i] for i in subset}, gate)
                    bits, mrr, latency = metrics(result)
                    print('|' + '|'.join([label, mode, *map(proportion, bits), mrr, latency]) + '|')
                    if mode == 'Legacy':
                        baseline = bits
                    else:
                        pairs = [paired(a, b) for a, b in zip(baseline, bits) if a]
                        notes.append(f'- {label} · ' + ', '.join(pairs))
        gains = hits(evaluate(new)) - hits(evaluate(old))
        blocked = gains - hits(evaluate(new, True))
        notes.append(f'- Gate chặn {len(blocked)} trong {len(gains)} hit mới.')
        if name == 'v4':
            for label, condition in [
                ('Dùng thuốc vào Dense', lambda i: new[i]['medication'] and new[i]['Evidence'] is not None),
                ('Từ chối sai', lambda i: new[i]['target'] and not new[i]['Docs']),
                ('Có kết quả nhưng trượt top 3', lambda i: new[i]['target'] and new[i]['Docs']
                    and new[i]['target'] not in new[i]['Docs'][:3]),
                ('Nhận nhầm', lambda i: not new[i]['target'] and new[i]['Docs']),
                ('Mới nhận nhầm', lambda i: not new[i]['target'] and new[i]['Docs'] and not old[i]['Docs']),
                ('Tìm đúng nhưng gate chặn', lambda i: not new[i]['Gate'] and new[i]['target'] in new[i]['Docs'][:3])
            ]:
                selected = [str(i+1) for i in ids if condition(i)]
                notes.append(f'- {label} ({len(selected)}) · ' + (', '.join(selected) or '—'))
        print('\n' + '\n'.join(notes))


if __name__ == '__main__':
    if (root / 'v4.jsonl').exists():
        cascade_report()
    else:
        report()
