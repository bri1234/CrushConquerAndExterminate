using GameAi.EconomyModel;

namespace GameAi.EconomyModel.Tests;

/// <summary>Supplies deliberately simple rules for the engine-independent fixture.</summary>
internal sealed class TestRules : IEconomyRules
{
    /// <inheritdoc/>
    public int LoadingCompletionTick(int startTick, int oilAmount) => startTick + oilAmount;
    /// <inheritdoc/>
    public int NextPaymentTick(int tick) => tick + 1;
    /// <inheritdoc/>
    public int UnloadingCompletionTick(int startTick, int resources) => startTick + resources;
    /// <inheritdoc/>
    public int ResourcesPerPayment => 1;
    /// <inheritdoc/>
    public int ExtractorDockTicks => 0;
    /// <inheritdoc/>
    public int StationDockTicks => 0;
    /// <inheritdoc/>
    public int EffectiveRate(int baseRate, int sharedProducts, bool construction, int buildingSpeed) =>
        Math.Max(1, baseRate / sharedProducts) * (construction ? buildingSpeed : 1);
    /// <inheritdoc/>
    public (int Resources, int Remainder) ConvertOil(int amount, int factor, int remainder) => (amount, 0);
}
