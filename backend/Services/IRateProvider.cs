using KuyumcuKur.Api.Dtos;
using KuyumcuKur.Api.Models;

namespace KuyumcuKur.Api.Services;

public interface IRateProvider
{
    string ProviderKey { get; }
    bool IsSimulation { get; }
    bool Matches(DataSource source);
    Task<Dictionary<string, RawRateQuote>?> FetchRatesAsync(DataSource source, CancellationToken cancellationToken);
}
