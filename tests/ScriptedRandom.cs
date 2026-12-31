namespace PlayerWallet.Tests;

/// <summary>Returns queued draws and records the half-open ranges requested by the game.</summary>
internal sealed class ScriptedRandom(params int[] values) : Random
{
    private readonly Queue<int> _values = new(values);
    private readonly List<(int Min, int Max)> _ranges = [];

    public IReadOnlyList<(int Min, int Max)> Ranges => _ranges;

    public override int Next(int minValue, int maxValue)
    {
        _ranges.Add((minValue, maxValue));
        int value = _values.Dequeue();
        Assert.InRange(value, minValue, maxValue - 1);
        return value;
    }
}
