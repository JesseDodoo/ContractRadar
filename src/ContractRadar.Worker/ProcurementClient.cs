using System.Net;
using System.Text.Json;

namespace ContractRadar.Worker;

public sealed record SourceNotice(string ExternalId, string RawJson, DateTimeOffset RetrievedAt);

public sealed class ProcurementClient(HttpClient http)
{
    // Find a Tender's OCDS release packages endpoint supports updatedFrom / updatedTo
    // paging; retain every raw release so the later lifecycle model can be rebuilt.
    public async Task<IReadOnlyList<SourceNotice>> FetchPageAsync(
        DateTimeOffset from, DateTimeOffset to, int page, CancellationToken ct)
    {
        var query = $"api/1.0/ocdsReleasePackages?updatedFrom={Uri.EscapeDataString(from.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss"))}&updatedTo={Uri.EscapeDataString(to.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss"))}&page={page}";
        using var response = await http.GetAsync(query, ct);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            throw new HttpRequestException("Find a Tender rate limit reached. Retry later.", null, response.StatusCode);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var root = doc.RootElement;
        if (!root.TryGetProperty("releases", out var releases) || releases.ValueKind != JsonValueKind.Array)
            throw new JsonException("OCDS release package has no releases array.");

        var collected = new List<SourceNotice>();
        foreach (var release in releases.EnumerateArray())
        {
            var id = release.TryGetProperty("id", out var value) ? value.GetString() : null;
            if (string.IsNullOrWhiteSpace(id)) continue;
            collected.Add(new SourceNotice(id, release.GetRawText(), DateTimeOffset.UtcNow));
        }
        return collected;
    }
}
