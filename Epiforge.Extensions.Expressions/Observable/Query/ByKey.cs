namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// A query which goes by which elements of another query have a key in common
/// </summary>
/// <remarks>
/// Those of one key are kept in the order of the query below. A run which leaves or joins there is a run among those of each key too, so each key has one change to follow.
/// </remarks>
abstract class ByKey<T, TKey, TResult> :
    Derived<T, TResult>
{
    protected ByKey(Query<T> over, Reading<T, TKey> selector, IEqualityComparer<TKey>? comparer) :
        base(over, selector.Plan)
    {
        this.comparer = KeyComparer<TKey>.For(comparer);
        kins = new(this.comparer);
        key = selector.Evaluate;
        find = (element, own, shared) => KinOf(selector.Evaluate(element, own, shared), own);
    }

    readonly KeyComparer<TKey>? comparer;
    readonly List<Kin> emptied = [];
    readonly Evaluator<T, Kin> find;
    readonly Evaluator<T, TKey> key;
    readonly Dictionary<Key<TKey>, Kin> kins;
    protected readonly Places<T, Member> members = new();

    /// <summary>
    /// What the changes to come are kept in for the keys they touch, of which there are at most two: those between which an element goes
    /// </summary>
    Stir? spare;

    /// <summary>
    /// All there are, of which some may have no members
    /// </summary>
    protected IReadOnlyCollection<Kin> Kins =>
        kins.Values;

    Few<Member> Admit(in Few<Link<T>> links)
    {
        var admitted = default(Few<Member>);
        for (var i = 0; i < links.Count; ++i)
        {
            var member = new Member(this, links[i]);
            if (!links[i].IsMissing && TryEvaluate(find, member, out var kin))
                member.Kin = kin;
            admitted.Add(member);
        }
        return admitted;
    }

    /// <summary>
    /// Has the members of each key be what they are after a change
    /// </summary>
    static void Apply(in Few<Kin> touched)
    {
        for (var i = 0; i < touched.Count; ++i)
        {
            var kin = touched[i];
            kin.Left = kin.Members.RemoveRange(kin.At, kin.Leaving);
            kin.Members.InsertRange(kin.At, kin.Joining);
        }
    }

    public bool AreAlike(TKey x, TKey y) =>
        comparer?.Equals(new(x), new(y)) ?? EqualityComparer<TKey>.Default.Equals(x, y);

    /// <summary>
    /// Runs once members have left, joined or moved, and tells of it
    /// </summary>
    protected abstract void Follow(in Turn turn);

    /// <summary>
    /// Runs before members leave and join
    /// </summary>
    protected abstract void Foretell(in Turn turn);

    /// <summary>
    /// Runs once a key without members is forgotten
    /// </summary>
    protected virtual void Forget(Kin kin)
    {
    }

    Kin KinOf(TKey key, Reach<T>? by)
    {
        if (!kins.TryGetValue(new(key), out var kin) || kin.IsForgotten)
        {
            kins[new(key)] = kin = Make(key);
            if (by?.Pass() is { Length: > 0 } held)
                kin.Held = held;
        }
        return kin;
    }

    /// <summary>
    /// Lets go of what the reading which made a key made for it
    /// </summary>
    void LetGoOfKey(Kin kin)
    {
        if (kin.Held is not { } held)
            return;
        kin.Held = null;
        foreach (var one in held)
            Reach<T>.LetGo(this, one);
    }

    void LetGoOfEmptied()
    {
        if (emptied.Count == 0)
            return;
        foreach (var kin in emptied)
            if (kin.Members.Count == 0 && !kin.IsForgotten)
            {
                kin.IsForgotten = true;
                try
                {
                    kins.Remove(new(kin.Key));
                }
                catch (Exception ex)
                {
                    Observer.Report(ex, ObserverFaultKind.ConsumerHandler, comparer);
                }
                Forget(kin);
                LetGoOfKey(kin);
            }
        emptied.Clear();
    }

    protected virtual Kin Make(TKey key) =>
        new(key);

    /// <summary>
    /// Whether a key is kept when its last member leaves
    /// </summary>
    protected virtual bool Retains =>
        false;

    protected sealed override void Reconsider(Node node)
    {
        var member = (Member)node;
        if (Renewed(member, out var kin))
            Rekey(member, kin);
        LetGoOfEmptied();
    }

    protected sealed override bool TryReadAgain(Node node) =>
        TryReadAgain(key, node);

    protected sealed override void ReconsiderAll()
    {
        var renewed = new List<(Member Member, Kin? Kin)>();
        for (var member = members.Count > 0 ? members[0] : null; member is not null; member = members.Next(member))
            if (Renewed(member, out var kin))
                renewed.Add((member, kin));
        if (renewed.Count > 1)
            BeginSteps();
        foreach (var (member, kin) in renewed)
            Rekey(member, kin);
        if (renewed.Count > 1)
            EndSteps();
        LetGoOfEmptied();
    }

    protected sealed override void Refill(in Few<Link<T>> elements)
    {
        var joining = Admit(elements);
        var touched = default(Few<Kin>);
        foreach (var kin in kins.Values)
            if (kin.Members.Count > 0)
            {
                Touch(kin, null, ref touched);
                (kin.At, kin.Leaving) = (0, kin.Members.Count);
            }
        Take(0, members.Count, joining, touched, true);
    }

    void Rekey(Member member, Kin? kin)
    {
        var touched = default(Few<Kin>);
        if (member.Kin is { } before)
        {
            Touch(before, member, ref touched);
            before.Leaving = 1;
        }
        member.Kin = kin;
        if (kin is not null)
        {
            Touch(kin, member, ref touched);
            kin.Joining.Add(member);
        }
        var turn = new Turn(-1, default, default, touched, false);
        Foretell(turn);
        Apply(touched);
        Follow(turn);
        Settle(touched);
    }

    bool Renewed(Member member, out Kin? kin)
    {
        if (!TryEvaluate(find, member, out kin!))
            kin = null;
        return kin != member.Kin;
    }

    /// <summary>
    /// Forgets what a change did to each key
    /// </summary>
    void Settle(in Few<Kin> touched)
    {
        for (var i = 0; i < touched.Count; ++i)
        {
            var kin = touched[i];
            var stir = kin.Stir!;
            (stir.Leaving, stir.Left, stir.Joining, stir.First) = (0, default, default, null);
            if (spare?.Next is null)
                (stir.Next, spare) = (spare, stir);
            kin.Stir = null;
            if (kin.Members.Count == 0 && !Retains)
                emptied.Add(kin);
        }
    }

    protected sealed override void Shift(in Change<T> change)
    {
        var touched = default(Few<Kin>);
        var from = members[change.From];
        for (var i = 0; i < change.Old.Count; ++i)
            if (members[change.From + i].Kin is { } kin)
            {
                Touch(kin, from, ref touched);
                ++kin.Leaving;
            }
        var moving = members.RemoveRange(change.From, change.Old.Count);
        members.InsertRange(change.To, moving);
        for (var i = 0; i < touched.Count; ++i)
        {
            var kin = touched[i];
            kin.Joining = kin.Members.RemoveRange(kin.At, kin.Leaving);
            kin.To = kin.FirstFrom(moving[0]);
            kin.Members.InsertRange(kin.To, kin.Joining);
        }
        Follow(new Turn(change.From, moving, moving, touched, false) { To = change.To });
        Settle(touched);
    }

    protected sealed override void Splice(in Change<T> change)
    {
        var joining = Admit(change.New);
        var touched = default(Few<Kin>);
        var from = change.At < members.Count ? members[change.At] : null;
        for (var i = 0; i < change.Old.Count; ++i)
            if (members[change.At + i].Kin is { } kin)
            {
                Touch(kin, from, ref touched);
                ++kin.Leaving;
            }
        for (var i = 0; i < joining.Count; ++i)
            if (joining[i].Kin is { } kin)
                Touch(kin, from, ref touched);
        Take(change.At, change.Old.Count, joining, touched, false);
    }

    void Take(int at, int count, in Few<Member> joining, Few<Kin> touched, bool isAll)
    {
        for (var i = 0; i < joining.Count; ++i)
            if (joining[i].Kin is { } kin)
            {
                Touch(kin, null, ref touched);
                kin.Joining.Add(joining[i]);
            }
        var leaving = default(Few<Member>);
        for (var i = 0; i < count; ++i)
            leaving.Add(members[at + i]);
        var turn = new Turn(at, leaving, joining, touched, isAll);
        Foretell(turn);
        members.RemoveRange(at, count);
        members.InsertRange(at, joining);
        Apply(touched);
        Follow(turn);
        for (var i = 0; i < leaving.Count; ++i)
            leaving[i].Leave(this);
        Settle(touched);
        LetGoOfEmptied();
    }

    /// <summary>
    /// Notes that a change does something to those of a key, and where among them: before the first which doesn't stand before a certain member
    /// </summary>
    void Touch(Kin kin, Member? from, ref Few<Kin> touched)
    {
        if (kin.Stir is not null)
            return;
        var stir = spare ?? new();
        (spare, stir.Next) = (stir.Next, null);
        kin.Stir = stir;
        kin.At = kin.FirstFrom(from);
        kin.First = kin.Members.Count > 0 ? kin.Members[0] : null;
        touched.Add(kin);
    }

    protected bool TryFind(TKey key, [NotNullWhen(true)] out Kin? kin) =>
        kins.TryGetValue(new(key), out kin);

    protected override void UnhookNodes()
    {
        for (var member = members.Count > 0 ? members[0] : null; member is not null; member = members.Next(member))
            member.Leave(this);
        foreach (var kin in kins.Values)
            LetGoOfKey(kin);
    }

    /// <summary>
    /// Those members which have a key in common
    /// </summary>
    protected internal class Kin(TKey key)
    {
        internal bool IsForgotten;

        /// <summary>
        /// What was made for the key, which isn't disposed of while this holds it
        /// </summary>
        internal Shared[]? Held;

        internal readonly TKey Key = key;
        internal Few<Member> Members;

        /// <summary>
        /// What the change under way does to them, or <c>null</c> if there is none
        /// </summary>
        internal Stir? Stir;

        internal ref int At =>
            ref Stir!.At;

        internal ref Member? First =>
            ref Stir!.First;

        internal ref Few<Member> Joining =>
            ref Stir!.Joining;

        internal ref int Leaving =>
            ref Stir!.Leaving;

        internal ref Few<Member> Left =>
            ref Stir!.Left;

        internal ref int To =>
            ref Stir!.To;

        internal int FirstFrom(Member? from)
        {
            int low = 0, high = Members.Count;
            if (from is null || high == 0 || Members[high - 1].ComparePlaceTo(from) < 0)
                return high;
            while (low < high)
            {
                var middle = low + high >>> 1;
                if (Members[middle].ComparePlaceTo(from) < 0)
                    low = middle + 1;
                else
                    high = middle;
            }
            return low;
        }
    }

    /// <summary>
    /// An element below and those it has its key in common with, unless finding the key threw
    /// </summary>
    protected internal sealed class Member(ByKey<T, TKey, TResult> owner, Link<T> taken) :
        Node(owner, taken)
    {
        internal Kin? Kin;
    }

    /// <summary>
    /// What a change does to those of one key, which only the keys it touches need to keep, and only until it is over
    /// </summary>
    protected internal sealed class Stir
    {
        internal int At;

        /// <summary>
        /// The first there was before the change
        /// </summary>
        internal Member? First;

        internal Few<Member> Joining;
        internal int Leaving;
        internal Few<Member> Left;

        /// <summary>
        /// Another which is spare too
        /// </summary>
        internal Stir? Next;

        internal int To;
    }

    /// <summary>
    /// A change below, or, in no place, a member which gets another key
    /// </summary>
    protected readonly record struct Turn(int At, Few<Member> Leaving, Few<Member> Joining, Few<Kin> Touched, bool IsAll)
    {
        internal int To { get; init; } = -1;
    }
}
