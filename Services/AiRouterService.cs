using KeyceCode.Models;
using System.Net.Http;

namespace KeyceCode.Services;

public sealed class AiRouterService
{
    private readonly IReadOnlyList<(AiProviderConfiguration Configuration, IAiChatProvider Provider)> providers;
    private readonly Dictionary<string, DateTimeOffset> cooldownUntil = new(StringComparer.OrdinalIgnoreCase);
    private readonly TimeSpan cooldown;

    public AiRouterService(IEnumerable<(AiProviderConfiguration Configuration, IAiChatProvider Provider)> providers, TimeSpan? cooldown = null)
    {
        this.providers = providers.ToArray();
        this.cooldown = cooldown ?? TimeSpan.FromSeconds(30);
    }

    public IReadOnlyList<string> ProviderNames => providers.Select(p => p.Configuration.Name).ToArray();

    public async Task<AiProviderResult> ChatAsync(IReadOnlyList<(string Role, string Content)> messages, CancellationToken cancellationToken = default)
    {
        if (messages.Count == 0) throw new ArgumentException("La conversation est vide.", nameof(messages));
        var failures = new List<string>();
        foreach (var (configuration, provider) in providers)
        {
            if (cooldownUntil.TryGetValue(configuration.Name, out var until) && until > DateTimeOffset.UtcNow) continue;
            try
            {
                var content = await provider.ChatAsync(configuration.Model, messages, cancellationToken);
                cooldownUntil.Remove(configuration.Name);
                return new AiProviderResult(configuration.Name, configuration.Model, content);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                cooldownUntil[configuration.Name] = DateTimeOffset.UtcNow.Add(cooldown);
                var reason = DescribeFailure(ex);
                if (!string.IsNullOrEmpty(configuration.ApiKey))
                    reason = reason.Replace(configuration.ApiKey, "[clé masquée]", StringComparison.Ordinal);
                if (reason.Length > 240) reason = reason[..240] + "…";
                failures.Add($"{configuration.Name} : {reason}");
            }
        }
        throw new InvalidOperationException(failures.Count == 0
            ? "Aucun fournisseur IA n’est disponible."
            : "Les fournisseurs IA configurés ne répondent pas : " + string.Join(" ; ", failures) + ".");
    }

    private static string DescribeFailure(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            var message = current.Message?.Trim();
            if (!string.IsNullOrWhiteSpace(message) && (messages.Count == 0 || !string.Equals(messages[^1], message, StringComparison.Ordinal)))
                messages.Add(message);
            if (current.InnerException is null) break;
        }

        if (exception is HttpRequestException requestException && requestException.StatusCode is not null)
            messages.Add($"HTTP {(int)requestException.StatusCode.Value}");

        return messages.Count == 0 ? "erreur inconnue" : string.Join(" — ", messages);
    }
}
