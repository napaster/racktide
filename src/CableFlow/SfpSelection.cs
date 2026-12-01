namespace RackAutoCableFix;

public sealed record SfpChoice(int Type, float Speed, float Price);

public static class SfpSelection
{
    // Same compatibility and price/speed preference as RackAutoCable 1.5.3.
    public static int Pick(IEnumerable<SfpChoice> choices, int supported, float wanted, bool cheapest)
    {
        SfpChoice? best = null;
        foreach (var option in choices)
        {
            if (option.Price < 0 || (supported == 1 ? option.Type != 3 : option.Type == 3)) continue;
            bool better;
            if (best == null) better = true;
            else if (wanted > 0)
            {
                var fits = option.Speed >= wanted;var bestFits = best.Speed >= wanted;
                better = fits != bestFits ? fits : fits ? option.Price < best.Price : option.Speed > best.Speed;
            }
            else better = cheapest ? option.Price < best.Price : option.Speed > best.Speed;
            if (better) best = option;
        }
        return best?.Type ?? -1;
    }
}
