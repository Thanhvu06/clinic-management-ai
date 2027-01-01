using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class RagRecallTests
{
    [Fact]
    public void Locked_questions_are_balanced_and_disjoint()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "AI", "Knowledge", "Eval", "rag-dev-questions-v3.json");
        var json = File.ReadAllText(path).ReplaceLineEndings("\n");
        Assert.Equal("9D2F70ED0B9F5B66E4A653AABF03DA02770B66222DB56A36118C308DB47727BD",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(json))));
        var rows = JsonSerializer.Deserialize<JsonElement[]>(json)!;
        Assert.Equal(240, rows.Select(r => KnowledgeText.Normalize(r.GetProperty("question").GetString()!)).Distinct().Count());
        foreach (var split in new[] { "tune", "check" })
        {
            var part = rows.Where(r => r.GetProperty("split").GetString() == split).ToArray();
            Assert.Equal(40, part.Count(r => r.GetProperty("type").GetString() == "near"));
            Assert.Equal(20, part.Count(r => r.GetProperty("type").GetString() == "far"));
            foreach (var doc in new MarkdownKnowledgeCatalog().Chunks.Select(c => c.Source.DocId).Distinct())
                Assert.Equal(5, part.Count(r => r.GetProperty("docId").GetString() == doc));
        }
    }

    [Theory]
    [InlineData(RetrievalMode.Dense)]
    [InlineData(RetrievalMode.Hybrid)]
    [InlineData(RetrievalMode.HybridFolded)]
    public async Task Full_index_can_recover_without_lexical_hits_and_fall_back_on_error(RetrievalMode mode)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var catalog = new MarkdownKnowledgeCatalog();
            var handler = new Embeddings(catalog.Chunks.Count, mode == RetrievalMode.HybridFolded);
            using var http = new HttpClient(handler);
            var environment = Mock.Of<IHostEnvironment>(x => x.ContentRootPath == folder.FullName);
            ClinicKnowledgeRetriever Create(RetrievalMode kind)
            {
                var options = Options.Create(new OllamaOptions { IsEnabled = true, RetrievalMode = kind });
                return new(catalog, new OllamaKnowledgeClient(http, options), options, environment,
                    NullLogger<ClinicKnowledgeRetriever>.Instance);
            }
            using var legacy = Create(RetrievalMode.Legacy);
            using var engine = Create(mode);
            await engine.BuildEmbeddingsAsync();
            Assert.True(engine.EmbeddingsReady);
            const string query = "xyzzy zzzz";
            Assert.Empty((await legacy.RetrieveAsync(query)).Hits);
            var hit = await engine.RetrieveAsync(query);
            Assert.Equal(catalog.Chunks[0], hit.Hits.First().Chunk);
            if (mode == RetrievalMode.HybridFolded)
                Assert.Empty((await engine.RetrieveAsync("xyzzy zzzá")).Hits);
            handler.Weak = true;
            Assert.Empty((await engine.RetrieveAsync(query)).Hits);
            handler.Fail = true;
            const string visit = "Chuẩn bị gì trước khi đi khám";
            var expected = await legacy.RetrieveAsync(visit);
            var actual = await engine.RetrieveAsync(visit);
            Assert.False(actual.HybridUsed);
            Assert.NotEmpty(actual.Hits);
            Assert.Equal(expected.Hits.ToArray(), actual.Hits.ToArray());
            Assert.All(actual.Hits, h => Assert.Equal("prepare-visit", h.Chunk.Source.DocId));
            await legacy.BuildEmbeddingsAsync();
            Assert.Equal(2, Directory.GetFiles(folder.FullName, "*.json", SearchOption.AllDirectories).Length);
        }
        finally { folder.Delete(true); }
    }

    private sealed class Embeddings(int count, bool folded) : HttpMessageHandler
    {
        private int _index;
        public bool Fail { get; set; }
        public bool Weak { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK);
            var input = (await request.Content!.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("input");
            float[][] vectors;
            if (_index < (folded ? 2 : 1) * count || input[0].GetString()!.Contains('—'))
                vectors = input.EnumerateArray().Select(_ => _index++ == (folded ? count : 0) ? new float[] { 1, 0, 0 } : [0, 1, 0]).ToArray();
            else
            {
                if (Fail) return new(HttpStatusCode.ServiceUnavailable);
                vectors = Weak ? [[0, 0, 1]] : [[1, 0, 0]];
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = vectors }) };
        }
    }
}
