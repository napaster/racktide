namespace RackPilot;

public static class FrameBudget
{
    // At most one indivisible native operation can exceed the budget. Never start the next one afterward.
    public static bool Advance(IEnumerator<int> work, Func<double> elapsedMilliseconds, double budgetMs = 1, int maxSteps = 128)
    {
        for (var step = 0; step < maxSteps && (step == 0 || elapsedMilliseconds() < budgetMs); step++)
            if (!work.MoveNext()) return true;
        return false;
    }
}
