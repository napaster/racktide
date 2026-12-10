namespace RackPilot;

// Detached transaction checks. Native access remains in SanAssign on the game thread.
internal static class SanTransactions
{
    internal sealed record Snapshot(long CapacityGB, Dictionary<string, long>? Assignments)
    {
        public Snapshot Copy() => new(CapacityGB, Assignments == null ? null : new(Assignments, StringComparer.Ordinal));
        public bool Same(Snapshot other, bool rawNull = false) => CapacityGB == other.CapacityGB &&
            (!rawNull || (Assignments == null) == (other.Assignments == null)) &&
            (Assignments?.Count ?? 0) == (other.Assignments?.Count ?? 0) &&
            (Assignments == null || Assignments.All(x => other.Assignments != null &&
                other.Assignments.TryGetValue(x.Key, out var value) && value == x.Value));
    }

    public static void Apply(Snapshot before, IReadOnlyList<Domain.SanAssignment> ordered,
        Func<Snapshot> capture, Action<Domain.SanAssignment> assign, Action<Snapshot> restore, Action refresh)
    {
        var original = before.Copy();
        if (!original.Same(capture(), true))
            throw new InvalidOperationException("Storage configuration changed before assignment. Review again.");
        var values = original.Assignments == null ? new Dictionary<string, long>(StringComparer.Ordinal) : new Dictionary<string, long>(original.Assignments, StringComparer.Ordinal);
        try
        {
            foreach (var item in ordered)
            {
                assign(item);
                if (item.Gb == 0) values.Remove(item.ServerId); else values[item.ServerId] = item.Gb;
            }
            refresh();
            if (!new Snapshot(original.CapacityGB, values).Same(capture()))
                throw new InvalidOperationException("The game did not apply exactly the requested storage assignments.");
        }
        catch (Exception originalError)
        {
            var failures = new List<Exception>();
            try { restore(original.Copy()); } catch (Exception ex) { failures.Add(ex); }
            try { refresh(); } catch (Exception ex) { failures.Add(ex); }
            try
            {
                if (!original.Same(capture(), true))
                    failures.Add(new InvalidOperationException("Storage rollback verification failed."));
            }
            catch (Exception ex) { failures.Add(ex); }
            if (failures.Count != 0)
                throw new AggregateException("Storage assignment failed and rollback was incomplete. Inspect the storage box before saving.", new[] { originalError }.Concat(failures));
            throw new InvalidOperationException("Storage assignment failed; original assignments were restored. " + originalError.Message, originalError);
        }
    }
}
