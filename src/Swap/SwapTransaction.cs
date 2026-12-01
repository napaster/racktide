namespace QuickSwap;

public static class SwapTransaction
{
    public static void Run(int price, Func<int, bool> changeMoney, Action replace, Action restore, Action consumeSpare)
    {
        if (price < 0) throw new ArgumentOutOfRangeException(nameof(price));
        if (price > 0 && !changeMoney(-price)) throw new InvalidOperationException("Not enough money for this replacement.");
        try { replace(); consumeSpare(); }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            try { restore(); } catch (Exception ex) { errors.Add(ex); }
            if (price > 0)
                try { if (!changeMoney(price)) throw new InvalidOperationException("The game rejected the refund."); }
                catch (Exception ex) { errors.Add(ex); }
            if (errors.Count > 1) throw new AggregateException("Replacement failed; review the QuickSwap log before saving.", errors);
            throw;
        }
    }

    public static int RatedSeconds(double hours)
    {
        var seconds = hours * 3600;
        if (!double.IsFinite(seconds) || seconds < 1 || seconds > int.MaxValue / 2)
            throw new InvalidOperationException("This model has no valid rated service life.");
        return checked((int)Math.Round(seconds));
    }

    public static void ValidateSpare(bool sameModel, bool mounted, bool carried, bool connected, bool modules, bool broken, int remaining, int untilFailure)
    {
        if (!sameModel) throw new InvalidOperationException("The spare must be the same switch model and port layout.");
        if (mounted || carried) throw new InvalidOperationException("Place the spare loose on the floor, outside a rack, trolley or storage shelf.");
        if (connected || modules) throw new InvalidOperationException("Disconnect all cables and remove the spare's SFP modules first. The installed switch keeps its own modules.");
        if (broken || remaining <= 0 || untilFailure <= 0) throw new InvalidOperationException("Choose a working spare with remaining service life.");
    }
}
