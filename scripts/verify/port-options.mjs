const portFlags = { '--backend-port': 'backend', '--frontend-port': 'frontend' };

function toPort(value, source) {
    const port = Number(value);
    if (!/^\d+$/.test(String(value)) || port < 1024 || port > 65535) throw new Error(`${source} must be a port number between 1024 and 65535, got "${value}".`);
    return port;
}

// Lets two sessions run the browser scripts side by side; CLI flags win over environment variables, which win over defaults.
export function resolvePortOptions(args, env, envPrefix, defaults) {
    const ports = { ...defaults };
    const sources = { backend: 'default', frontend: 'default' };
    for (const kind of ['backend', 'frontend']) {
        const name = `${envPrefix}_${kind.toUpperCase()}_PORT`;
        if (env[name] !== undefined && env[name] !== '') {
            ports[kind] = toPort(env[name], name);
            sources[kind] = name;
        }
    }
    const rest = [];
    for (let index = 0; index < args.length; index++) {
        const [flag, inline] = args[index].split(/=(.*)/s, 2);
        const kind = portFlags[flag];
        if (!kind) {
            rest.push(args[index]);
            continue;
        }
        const value = inline ?? args[++index];
        if (value === undefined) throw new Error(`${flag} requires a port number.`);
        ports[kind] = toPort(value, flag);
        sources[kind] = flag;
    }
    if (ports.backend === ports.frontend) throw new Error(`Backend and frontend ports must differ (both ${ports.backend}).`);
    return { backendPort: ports.backend, frontendPort: ports.frontend, sources, rest };
}
