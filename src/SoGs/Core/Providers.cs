using SoGs.Interop;

namespace SoGs.Core;

public sealed class ProviderReadContext
{
    public required IReadOnlyList<HidCollection> Collections { get; init; }
    public required Settings Settings { get; init; }
    public required DateTime NowUtc { get; init; }
    public Func<string, bool> IsHidden { get; init; } = _ => false;
}

public interface IStandaloneProvider
{
    string Name { get; }
    IEnumerable<DeviceReading> Discover(ProviderReadContext context);
}

public sealed class ProviderRegistry
{
    private readonly List<IStandaloneProvider> _providers = new();

    public ProviderRegistry(IEnumerable<IStandaloneProvider> providers)
    {
        _providers.AddRange(providers);
    }

    public IReadOnlyList<IStandaloneProvider> Providers => _providers;

    public List<DeviceReading> ReadAll(ProviderReadContext context)
    {
        HidGate.BeginReadingTurn();
        var results = new List<DeviceReading>();
        foreach (var provider in _providers)
        {
            try
            {
                results.AddRange(provider.Discover(context));
            }
            catch (Exception ex)
            {
                Log.Error($"Provider.{provider.Name}", ex);
            }
        }
        return results;
    }
}
