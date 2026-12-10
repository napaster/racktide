using RackPilot;

static class SanTransactionChecks
{
    public static void Run(Action<bool, string> check)
    {
        var before = new SanTransactions.Snapshot(8000, new() { ["a"] = 4000, ["b"] = 2000 });
        var ordered = new[] { new Domain.SanAssignment("a", 0), new Domain.SanAssignment("b", 6000) };
        var state = before.Copy(); var refreshes = 0;
        SanTransactions.Snapshot Capture() => state.Copy();
        void Write(Domain.SanAssignment item)
        {
            state = state with { Assignments = state.Assignments ?? new() };
            if (item.Gb == 0) state.Assignments.Remove(item.ServerId); else state.Assignments[item.ServerId] = item.Gb;
        }
        void Restore(SanTransactions.Snapshot saved) => state = saved.Copy();
        void Refresh() => refreshes++;
        bool Fails(Action run, bool incomplete = false)
        {
            try { run(); return false; }
            catch (Exception ex) { return incomplete ? ex is AggregateException : ex is not AggregateException; }
        }
        SanTransactions.Apply(before, ordered, Capture, Write, Restore, Refresh);
        check(state.Assignments!.Count == 1 && state.Assignments["b"] == 6000 && refreshes == 1, "SAN batches preserve the requested final allocation and refresh once");

        state = before.Copy(); var calls = 0;
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, item => { Write(item); if (++calls == 2) throw new Exception("native failure"); }, Restore, Refresh)) && before.Same(Capture(), true), "A native failure after partial mutation restores every SAN assignment");

        state = before.Copy();
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, item => Write(item with { Gb = 1 }), Restore, Refresh)) && before.Same(Capture(), true), "Native assignment clamping is detected and rolled back");

        state = before.Copy();
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, item => { Write(item); state.Assignments!["unrelated"] = 1; }, Restore, Refresh)) && before.Same(Capture(), true), "Changes to unrelated SAN assignments fail the full postcondition and roll back");

        state = before.Copy(); refreshes = 0;
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, Write, Restore, () => { if (++refreshes == 1) throw new Exception("refresh failure"); })) && before.Same(Capture(), true) && refreshes == 2, "A post-write SAN refresh failure restores and refreshes the original state");

        state = before.Copy();
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, item => { Write(item); throw new Exception("write"); }, _ => throw new Exception("restore"), Refresh), true), "A failed SAN restore is reported as incomplete rollback");

        state = before.Copy();
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, item => { Write(item); throw new Exception("write"); }, _ => { }, Refresh), true), "A silently incomplete SAN restore is detected by raw-state verification");

        var absent = new SanTransactions.Snapshot(8000, null); state = absent.Copy();
        check(Fails(() => SanTransactions.Apply(absent, new[] { new Domain.SanAssignment("a", 1) }, Capture, item => { Write(item); throw new Exception("write"); }, Restore, Refresh)) && state.Assignments == null, "SAN rollback preserves an originally null assignment map");

        var over = before with { CapacityGB = 1000 }; state = over.Copy();
        check(Fails(() => SanTransactions.Apply(over, ordered, Capture, item => { Write(item); throw new Exception("write"); }, Restore, Refresh)) && over.Same(Capture(), true), "SAN rollback restores an original over-capacity map without assignment clamping");

        state = before with { CapacityGB = 7999 }; var writes = 0; var restores = 0;
        check(Fails(() => SanTransactions.Apply(before, ordered, Capture, _ => writes++, _ => restores++, Refresh)) && writes == 0 && restores == 0, "A stale SAN snapshot fails before writes or restoration can overwrite newer state");
    }
}
