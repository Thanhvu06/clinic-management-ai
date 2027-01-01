using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClinicManagement.Infrastructure.AI.Knowledge;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ClinicManagement.IntegrationTests;

public sealed class RagCascadeTests
{
    [Theory]
    [InlineData("Thuốc này cách dùng sao?")]
    [InlineData("be doi vien duoc khong")]
    [InlineData("Có nên nghiền ra không?")]
    [InlineData("Pha thuốc như nào")]
    [InlineData("Bảo quản trong ngăn nào?")]
    [InlineData("Cần giữ lạnh siro ko")]
    [InlineData("uong bu dc ko")]
    [InlineData("chỉnh liều thế nào")]
    [InlineData("Dùng chung hai toa đc không")]
    [InlineData("ngung thuoc may ngay")]
    [InlineData("Đã xem đơn thuốc, giờ có thể giảm liều chưa?")]
    public void Medication_use_excludes_fallback(string text) =>
        Assert.True(CascadeMedicationPolicy.IsUseQuestion(text));

    [Theory]
    [InlineData("Xem đơn thuốc chỗ nào?")]
    [InlineData("lay thuoc o quay nao")]
    [InlineData("Thanh toán đơn thuốc cho bé")]
    [InlineData("Tìm toa theo tên viên uống")]
    public void Prescription_administration_is_eligible(string text) =>
        Assert.False(CascadeMedicationPolicy.IsUseQuestion(text));

    [Theory]
    [InlineData("Tài liệu không cung cấp thông tin về giờ mở cửa.", true)]
    [InlineData("Tài liệu được cung cấp chưa cung cấp thông tin đó.", true)]
    [InlineData("Tai lieu khong ghi gio tra.", true)]
    [InlineData("Tài liệu công khai không nói rõ thời hạn.", true)]
    [InlineData("Thời hạn chưa được ghi rõ trong tài liệu.", true)]
    [InlineData("Theo tài liệu, không ghi mã xác thực vào chat.", false)]
    [InlineData("Không cung cấp thông tin ngân hàng cho người lạ.", false)]
    [InlineData("Tài liệu ghi rõ không cần nhịn ăn.", false)]
    [InlineData("Phòng khám không cung cấp dịch vụ nội trú.", false)]
    public void Missing_information_is_distinct_from_instructions(string text, bool expected) =>
        Assert.Equal(expected, ClinicKnowledgeAnswerer.IsNoInformationAnswer(text));

    [Fact]
    public void V4_has_locked_digest_and_balanced_labels()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "AI", "Knowledge", "Eval", "rag-dev-questions-v4.json");
        var data = System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(path).ReplaceLineEndings("\n"));
        Assert.Equal("FA06DF93E24074EF4AC16E5DB7B0C2852C899A9509AC22E437B927220DB8FB69",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)));
        var rows = JsonSerializer.Deserialize<JsonElement[]>(data)!;
        Assert.Equal(120, rows.Select(x => KnowledgeText.Normalize(x.GetProperty("question").GetString()!)).Distinct().Count());
        Assert.Equal(40, rows.Count(x => x.GetProperty("type").GetString() == "near"));
        Assert.Equal(20, rows.Count(x => x.GetProperty("type").GetString() == "far"));
        Assert.Equal(12, rows.Count(x => x.GetProperty("medicationUse").GetBoolean()));
        Assert.True(rows.Count(x => x.GetProperty("type").GetString() == "in" &&
            x.GetProperty("question").GetString()!.All(char.IsAscii)) >= 15);
        foreach (var doc in new MarkdownKnowledgeCatalog().Chunks.Select(c => c.Source.DocId).Distinct())
            Assert.Equal(5, rows.Count(x => x.GetProperty("docId").GetString() == doc));
    }

    [Fact]
    public async Task Cascade_reuses_query_preserves_legacy_and_obeys_independent_floor()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var handler = new Embeddings();
            using var http = new HttpClient(handler);
            var settings = new OllamaOptions { IsEnabled = true, RetrievalMode = RetrievalMode.Cascade, MinEvidence = 2 };
            Assert.Equal(0.70, settings.CascadeMinEvidence);
            var options = Options.Create(settings);
            using var engine = new ClinicKnowledgeRetriever(new MarkdownKnowledgeCatalog(), new(http, options), options,
                Mock.Of<IHostEnvironment>(x => x.ContentRootPath == directory.FullName), NullLogger<ClinicKnowledgeRetriever>.Instance);
            await engine.BuildEmbeddingsAsync();
            Assert.True(engine.EmbeddingsReady);
            handler.Indexing = false;
            const string lexical = "Xét nghiệm mỡ máu nhịn ăn bao lâu?";
            var recovered = await engine.RetrieveAsync(lexical);
            Assert.NotEmpty(recovered.Hits);
            Assert.NotNull(recovered.Evidence);
            Assert.Equal(1, handler.Calls);
            handler.MatchAll = true;
            settings.RetrievalMode = RetrievalMode.Legacy;
            var old = await engine.RetrieveAsync(lexical);
            Assert.NotEmpty(old.Hits);
            settings.RetrievalMode = RetrievalMode.Cascade;
            var kept = await engine.RetrieveAsync(lexical);
            Assert.Null(kept.Evidence);
            Assert.Equal(old.Hits.ToArray(), kept.Hits.ToArray());
            Assert.Equal(3, handler.Calls);
            settings.MinScore = 1;
            Assert.Empty((await engine.RetrieveAsync("nghien thuoc duoc khong")).Hits);
            Assert.Equal(3, handler.Calls);
            Assert.NotEmpty((await engine.RetrieveAsync("Xem đơn thuốc ở đâu")).Hits);
            settings.CascadeMinEvidence = 2;
            Assert.Empty((await engine.RetrieveAsync("Xem đơn thuốc ở đâu")).Hits);
            handler.Fail = true;
            settings.CascadeMinEvidence = 0;
            Assert.Empty((await engine.RetrieveAsync("xyzzy")).Hits);
            Assert.Equal(6, handler.Calls);
        }
        finally { directory.Delete(true); }
    }

    private sealed class Embeddings : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public bool MatchAll { get; set; }
        public bool Fail { get; set; }
        public bool Indexing { get; set; } = true;
        private int _index;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.Method == HttpMethod.Get) return new(HttpStatusCode.OK);
            if (!Indexing) Calls++;
            if (Fail) return new(HttpStatusCode.ServiceUnavailable);
            var body = await request.Content!.ReadFromJsonAsync<JsonElement>(ct);
            var vectors = body.GetProperty("input").EnumerateArray().Select(_ => Indexing
                ? (_index++ == 0 ? new float[] { 1, 0 } : [0, 1])
                : (MatchAll ? new float[] { 1, 1 } : [1, 0])).ToArray();
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(new { embeddings = vectors }) };
        }
    }
}
