using ClinicManagement.Application.AI.Knowledge;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClinicManagement.Infrastructure.AI.Knowledge;

public static class KnowledgeRegistration
{
    public static IServiceCollection AddClinicKnowledge(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OllamaOptions>().Bind(configuration.GetSection(OllamaOptions.SectionName))
            .Validate(options => Enum.IsDefined(options.RetrievalMode) && options.MinEvidence is >= 0 and <= 2.2 &&
                options.CascadeMinEvidence is >= 0 and <= 2.2 &&
                options.TimeoutSeconds is >= 1 and <= 120 && options.TopK is >= 1 and <= 10 &&
                options.LowIdfFallbackCosine is (null or >= 0 and <= 1) &&
                options.MinScore is > 0 and <= 1 && Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var uri) &&
                uri.IsLoopback && uri.Scheme == "http" && string.IsNullOrEmpty(uri.UserInfo), "Invalid local RAG configuration.")
            .ValidateOnStart();
        services.AddSingleton<MarkdownKnowledgeCatalog>();
        services.AddHttpClient("ClinicKnowledge", client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(2) });
        services.AddSingleton(sp => new OllamaKnowledgeClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicKnowledge"),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>()));
        services.AddSingleton(sp => new PatientEmergencySemanticGate(
            new OllamaKnowledgeClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicKnowledge"),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>()),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PatientEmergencySemanticGate>>()));
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<PatientEmergencySemanticGate>());
        services.AddSingleton(sp => new SemanticSafety.PatientSemanticSafetyGate(
            new OllamaKnowledgeClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicKnowledge"),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>()),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SemanticSafety.PatientSemanticSafetyGate>>()));
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<SemanticSafety.PatientSemanticSafetyGate>());
        services.AddSingleton(sp => new Semantic.ClinicSemanticRouter(
            new OllamaKnowledgeClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient("ClinicKnowledge"),
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>()),
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OllamaOptions>>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<Semantic.ClinicSemanticRouter>>()));
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<Semantic.ClinicSemanticRouter>());
        services.AddSingleton<ClinicKnowledgeRetriever>();
        services.AddSingleton<IClinicKnowledgeRetriever>(sp => sp.GetRequiredService<ClinicKnowledgeRetriever>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<ClinicKnowledgeRetriever>());
        services.AddSingleton<IClinicKnowledgeAnswerer>(sp => new ClinicKnowledgeAnswerer(
            sp.GetRequiredService<IClinicKnowledgeRetriever>(), sp.GetRequiredService<OllamaKnowledgeClient>(),
            filterUserCitations: true));
        return services;
    }
}
