namespace Epiforge.Extensions.Expressions.Observable;

/// <summary>
/// Marks a held slot whose value is to be made again where an evaluation next reaches it, because the contents of something it was made from announced a change, holding the value until the one made again is judged against it; an evaluation which does not reach the slot leaves the mark
/// </summary>
sealed class DirectRemake(object? held)
{
    static readonly MadeInstances retiring = new();
#if IS_NET_9_0_OR_GREATER
    static readonly Lock retiringAccess = new();
#else
    static readonly object retiringAccess = new();
#endif
    /// <summary>
    /// For each fault a slot holds which a value an initializer was to assign threw, the object constructed for it, which nothing else holds
    /// </summary>
    static readonly ConditionalWeakTable<object, object> leftByFaults = new();
    static int retiringCount;
    /// <summary>
    /// Values which were retiring that a consumer took over, so that the disposal waiting for each leaves it to the consumer
    /// </summary>
    static readonly HashSet<object> adopted = new(ReferenceEqualityComparer.Instance);
    static int adoptedCount;

    /// <summary>
    /// What a value of a type can hold that could be disposed of: nothing, itself, parts which could be, as a tuple's can, or fields which could be, followed through the fields of structures, as another structure's can
    /// </summary>
    enum Holding
    {
        Nothing,
        Itself,
        Parts,
        Fields
    }

    /// <summary>
    /// Reads each reference a value of a structure which is not a tuple holds that could be disposed of, through its fields and theirs, taking the value as it is rather than boxed, compiled once for each type
    /// </summary>
    static class FieldsOf<T>
    {
        internal static readonly Func<T, object?>[] Leaves = OwedInterrupts.Once(Build);

        static Func<T, object?>[] Build()
        {
            var instance = Expression.Parameter(typeof(T));
            var leaves = new List<Expression>();
            CollectLeaves(instance, leaves, true);
            var readers = new Func<T, object?>[leaves.Count];
            for (var i = 0; i < readers.Length; ++i)
                readers[i] = Expression.Lambda<Func<T, object?>>(leaves[i], instance).Compile();
            return readers;
        }
    }

    static readonly ConcurrentDictionary<Type, Func<object, object?>[]> boxedLeaves = new();

    /// <summary>
    /// Reads each reference a boxed value of a structure which is not a tuple holds that could be disposed of, for a tuple's part, compiled once for each type, the value itself not among them
    /// </summary>
    internal static Func<object, object?>[] BoxedLeavesOf(Type type) =>
        boxedLeaves.GetOrAdd(type, static type =>
        {
            var boxed = Expression.Parameter(typeof(object));
            var leaves = new List<Expression>();
            CollectLeaves(Expression.Convert(boxed, type), leaves, false);
            var readers = new Func<object, object?>[leaves.Count];
            for (var i = 0; i < readers.Length; ++i)
                readers[i] = Expression.Lambda<Func<object, object?>>(leaves[i], boxed).Compile();
            return readers;
        });

    /// <summary>
    /// Gathers an expression reading each reference that could be disposed of which a value of a structure holds, through its fields and theirs, and through the value of a nullable one where it has one, and boxing each structure reached which could be disposed of itself, the one specified among them where <paramref name="withItself"/> is set
    /// </summary>
    static void CollectLeaves(Expression instance, List<Expression> leaves, bool withItself)
    {
        var type = instance.Type;
        if (Nullable.GetUnderlyingType(type) is not null)
        {
            var inner = new List<Expression>();
            CollectLeaves(MadeInstance.ValueOf(instance), inner, withItself);
            foreach (var leaf in inner)
                leaves.Add(Expression.Condition(MadeInstance.HasValueOf(instance), leaf, Expression.Constant(null, typeof(object))));
            return;
        }
        if (withItself && ExpressionObserverOptions.IsDisposable(type))
            leaves.Add(Expression.Convert(instance, typeof(object)));
        foreach (var field in StructureFields.Of(type))
        {
            var fieldType = field.FieldType;
            if (fieldType.IsPointer || fieldType.IsByRef || fieldType.IsByRefLike)
                continue;
            if (!fieldType.IsValueType)
            {
                if (!ExpressionObserverOptions.CannotBeDisposed(fieldType))
                    leaves.Add(Expression.Convert(Expression.Field(instance, field), typeof(object)));
            }
            else if (KindOf(fieldType) != Holding.Nothing)
                CollectLeaves(Expression.Field(instance, field), leaves, true);
        }
    }

    /// <summary>
    /// Determines whether a structure holds, through its fields and theirs, a reference that could be disposed of
    /// </summary>
    static bool FieldsHold(Type type)
    {
        foreach (var field in StructureFields.Of(type))
        {
            var fieldType = field.FieldType;
            if (fieldType.IsPointer || fieldType.IsByRef || fieldType.IsByRefLike)
                continue;
            if (fieldType.IsValueType ? KindOf(fieldType) != Holding.Nothing : !ExpressionObserverOptions.CannotBeDisposed(fieldType))
                return true;
        }
        return false;
    }

    static bool IsSameLeaf(object? x, object? y) =>
        x is null ? y is null : y is not null && (MadeInstance.IsSame(x, y) || ExpressionObserverOptions.CannotBeDisposed(x.GetType()));

    /// <summary>
    /// What a value of a type can hold that could be disposed of, read once for each type, so that a check of a value of a type which can hold nothing of the kind costs nothing
    /// </summary>
    static class HoldingOf<T>
    {
        internal static readonly Holding Kind = OwedInterrupts.Once(static () => KindOf(typeof(T)));
        /// <summary>
        /// Whether a value of the type is a structure which could be disposed of itself
        /// </summary>
        internal static readonly bool IsStructure = OwedInterrupts.Once(static () => typeof(T).IsValueType && ExpressionObserverOptions.IsDisposable(Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T)));
    }

    /// <summary>
    /// Determines what a value of a type can hold that could be disposed of: a reference type which could be disposed of holds itself; a tuple holds parts where any of its parts can hold anything of the kind; any other structure holds fields where it could be disposed of itself, or where its fields, followed through the fields of structures, reach a reference or a structure that could be, and otherwise nothing, as a primitive does
    /// </summary>
    static Holding KindOf(Type type)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying)
            type = underlying;
        if (!type.IsValueType)
            return ExpressionObserverOptions.CannotBeDisposed(type) ? Holding.Nothing : Holding.Itself;
        if (!type.IsGenericType || !typeof(ITuple).IsAssignableFrom(type))
            return type.IsPrimitive || type.IsEnum || !ExpressionObserverOptions.IsDisposable(type) && !FieldsHold(type) ? Holding.Nothing : Holding.Fields;
        foreach (var part in type.GetGenericArguments())
            if (KindOf(part) != Holding.Nothing)
                return Holding.Parts;
        return Holding.Nothing;
    }

    /// <summary>
    /// The value the slot held when it was marked
    /// </summary>
    internal readonly object? Held = held;

    /// <summary>
    /// Yields the value a held slot holds, without its mark where it has one, or the object a fault it holds left constructed
    /// </summary>
    internal static object? HeldIn(object? slot)
    {
        var held = slot is DirectRemake remake ? remake.Held : slot;
        return held is DirectSlotFault && leftByFaults.TryGetValue(held, out var left) ? left : held;
    }

    /// <summary>
    /// Yields what a slot whose resolution threw is to hold, keeping with the fault the object specified, which was constructed before a value its initializer was to assign threw, so that it is disposed of with whatever the slot holds
    /// </summary>
    internal static object FaultLeaving(Exception fault, object? left)
    {
        var slotFault = DirectSlotFault.Of(fault);
        if (left is not null && slotFault is DirectSlotFault)
        {
            HeldValues.Hold(left);
            OwedInterrupts.Leaf((slotFault, left), static leaving => leftByFaults.Add(leaving.slotFault, leaving.left));
        }
        return slotFault;
    }

    /// <summary>
    /// Yields the bit standing for a held slot made again for a change of contents, by its place among such slots
    /// </summary>
    internal static long BitOf(int remakable) =>
        1L << remakable % 64;

    /// <summary>
    /// Marks each held slot of a record which the bits specified stand for and which holds a value or a fault, so that the next evaluation reaching it makes it again
    /// </summary>
    internal static void Mark(object?[] record, int[] remakeSlots, long bits)
    {
        for (var i = 0; i < remakeSlots.Length; ++i)
            if ((bits & BitOf(i)) != 0 && record[remakeSlots[i]] is var value && !ReferenceEquals(value, DirectObservableExpression.Unresolved) && value is not DirectRemake)
                record[remakeSlots[i]] = new DirectRemake(value);
    }

    /// <summary>
    /// Puts a value made in its slot where what the slot held as the make began was no mark, and otherwise judges it against the one the marked slot holds, by the comparer of the held subexpression's type, and yields the one the slot keeps: the held one where they are the very instance or equal, the one made again being left to be disposed of; the one made again where they are not equal, the slot held a fault, or the held one is retiring already because another slot holding the very instance let go of it, the held one being left to be disposed of, by each slot which held it; where the comparison throws, the one made again is left to be disposed of, the held one stays marked, and the comparison's exception is thrown
    /// </summary>
    internal static object? Judge(object?[] record, int slot, object? was, object? made, FastEqualityComparer comparer, int waitingSlot)
    {
        if (was is not DirectRemake)
            return record[slot] = made;
        var held = ((DirectRemake)record[slot]!).Held;
        if (ReferenceEquals(made, held))
        {
            record[slot] = held;
            return held;
        }
        if (held is DirectSlotFault)
        {
            Wait(record, waitingSlot, HeldIn(held), false);
            record[slot] = made;
            return made;
        }
        if (IsRetiring(held, made))
        {
            Wait(record, waitingSlot, held, true);
            record[slot] = made;
            return made;
        }
        bool equal;
        try
        {
            equal = comparer.Equals(held, made);
        }
        catch
        {
            Wait(record, waitingSlot, made, false);
            throw;
        }
        if (equal)
        {
            Wait(record, waitingSlot, made, false);
            record[slot] = held;
            return held;
        }
        Wait(record, waitingSlot, held, true);
        record[slot] = made;
        return made;
    }

    /// <summary>
    /// Judges a value made which the library is to dispose of as <see cref="Judge"/> does, counting it as held unless it is the very one the slot holds
    /// </summary>
    internal static object? JudgeDisposed(object?[] record, int slot, object? was, object? made, FastEqualityComparer comparer, int waitingSlot)
    {
        if (was is not DirectRemake || !ReferenceEquals(made, ((DirectRemake)record[slot]!).Held))
            HeldValues.Hold(made);
        return Judge(record, slot, was, made, comparer, waitingSlot);
    }

    /// <summary>
    /// Keeps the fault a make of a slot threw in the slot, leaving the value a marked slot held to be disposed of; a make which was interrupted leaves the slot marked, holding what it held, or unresolved
    /// </summary>
    internal static void Faulted(object?[] record, int slot, object? was, Exception fault, object? left, int waitingSlot)
    {
        if (was is not DirectRemake)
        {
            record[slot] = FaultLeaving(fault, left);
            return;
        }
        if (fault is ThreadInterruptedException)
        {
            Wait(record, waitingSlot, left, false);
            return;
        }
        var held = ((DirectRemake)record[slot]!).Held;
        Wait(record, waitingSlot, HeldIn(held), held is not DirectSlotFault);
        record[slot] = FaultLeaving(fault, left);
    }

    /// <summary>
    /// Adds a value to those of a record waiting to be disposed of, by exchange, so that a thread taking them meanwhile takes none twice, a value the slot held and let go of being retiring until it is disposed of
    /// </summary>
    static void Wait(object?[] record, int waitingSlot, object? value, bool retires)
    {
        if (value is null || value is DirectSlotFault)
            return;
        if (retires)
            Retiring(value);
        while (true)
        {
            var waiting = Volatile.Read(ref record[waitingSlot]);
            if (ReferenceEquals(Interlocked.CompareExchange(ref record[waitingSlot], new DirectWaiting(value, waiting as DirectWaiting), waiting), waiting))
                return;
        }
    }

    /// <summary>
    /// Determines whether equal values of a type are to be kept apart as instances: whether a value of it can hold anything that could be disposed of, itself or as a tuple's part
    /// </summary>
    internal static bool KeepsApart<T>() =>
        HoldingOf<T>.Kind != Holding.Nothing;

    /// <summary>
    /// Yields what reads each reference a value of a structure holds that could be disposed of, and each structure in it which could be itself, the value among them, taking the value as it is rather than boxed
    /// </summary>
    internal static Func<T, object?>[] LeavesOf<T>() =>
        FieldsOf<T>.Leaves;

    /// <summary>
    /// Determines whether an observation can hand a value of a type it made to a consumer: whether the value is itself a reference that could be disposed of, or a tuple whose parts could hold one; or a structure which could be disposed of; a value of another structure is never one an observation's held slot made, and so is never looked for
    /// </summary>
    internal static bool HandsOver<T>() =>
        HoldingOf<T>.Kind is Holding.Itself or Holding.Parts || HoldingOf<T>.IsStructure;

    /// <summary>
    /// Determines whether a value is the very instance specified, or holds it as a part of a tuple or a field of a structure, followed through
    /// </summary>
    internal static bool HoldsInstance(object value, object held)
    {
        if (MadeInstance.IsSame(value, held))
            return true;
        if (value is ITuple tuple)
        {
            for (int i = 0, ii = tuple.Length; i < ii; ++i)
                if (tuple[i] is { } part && HoldsInstance(part, held))
                    return true;
            return false;
        }
        if (!value.GetType().IsValueType)
            return false;
        var leaves = BoxedLeavesOf(value.GetType());
        for (var i = 0; i < leaves.Length; ++i)
            if (leaves[i](value) is { } leaf && HoldsInstance(leaf, held))
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether two values are the very same as far as anything they hold that could be disposed of goes: the very instance, or tuples whose parts which could be disposed of are the very instances; values of a type which can hold nothing of the kind always are
    /// </summary>
    internal static bool IsSameInstance<T>(T x, T y) =>
        HoldingOf<T>.Kind switch
        {
            Holding.Itself => MadeInstance.IsSame(x, y),
            Holding.Parts => x is null ? y is null : y is not null && PartsSame((ITuple)x, (ITuple)y),
            Holding.Fields => FieldsSame(x, y),
            _ => true
        };

    /// <summary>
    /// Determines whether two values of a structure hold the very same instances of what can be disposed of, as far as parts of tuples and fields of structures are followed, whatever else they hold, reading them without boxing either value; what an object of any other class holds is not looked into
    /// </summary>
    internal static bool HoldsSameDisposables<T>(T x, T y)
    {
        var leaves = FieldsOf<T>.Leaves;
        for (var i = 0; i < leaves.Length; ++i)
            if (!HoldsSameDisposables(leaves[i](x), leaves[i](y)))
                return false;
        return true;
    }

    static bool HoldsSameDisposables(object? x, object? y)
    {
        if (ReferenceEquals(x, y))
            return true;
        if (x is null || y is null)
            return false;
        if (x is IDisposable or IAsyncDisposable || y is IDisposable or IAsyncDisposable)
            return MadeInstance.IsSame(x, y);
        if (x is ITuple || y is ITuple)
        {
            if (x is not ITuple tuple || y is not ITuple other || tuple.Length != other.Length)
                return false;
            for (var i = 0; i < tuple.Length; ++i)
                if (!HoldsSameDisposables(tuple[i], other[i]))
                    return false;
            return true;
        }
        if (x is not ValueType && y is not ValueType)
            return true;
        if (x.GetType() != y.GetType())
            return false;
        var leaves = BoxedLeavesOf(x.GetType());
        for (var i = 0; i < leaves.Length; ++i)
            if (!HoldsSameDisposables(leaves[i](x), leaves[i](y)))
                return false;
        return true;
    }

    /// <summary>
    /// Determines whether the references two values of a structure hold that could be disposed of are the very instances, reading them without boxing either value
    /// </summary>
    static bool FieldsSame<T>(T x, T y)
    {
        var leaves = FieldsOf<T>.Leaves;
        for (var i = 0; i < leaves.Length; ++i)
            if (!IsSameLeaf(leaves[i](x), leaves[i](y)))
                return false;
        return true;
    }

    /// <summary>
    /// Determines whether the parts of two tuples which could be disposed of are the very instances
    /// </summary>
    static bool PartsSame(ITuple x, ITuple y)
    {
        if (x.Length != y.Length)
            return false;
        for (var i = 0; i < x.Length; ++i)
            if (!IsSamePart(x[i], y[i]))
                return false;
        return true;
    }

    static bool IsSamePart(object? x, object? y) =>
        x is null ? y is null : y is not null && (x.GetType().IsValueType ? x is ITuple tuple ? y is ITuple other && x.GetType() == y.GetType() && PartsSame(tuple, other) : MadeInstance.IsStructure(x) || MadeInstance.IsStructure(y) ? MadeInstance.IsSame(x, y) : x.GetType() != y.GetType() || BoxedFieldsSame(x, y) : ReferenceEquals(x, y) || ExpressionObserverOptions.CannotBeDisposed(x.GetType()));

    static bool BoxedFieldsSame(object x, object y)
    {
        var leaves = BoxedLeavesOf(x.GetType());
        for (var i = 0; i < leaves.Length; ++i)
            if (!IsSameLeaf(leaves[i](x), leaves[i](y)))
                return false;
        return true;
    }

    static int PartsHashCode(ITuple tuple)
    {
        var hashCode = new HashCode();
        for (var i = 0; i < tuple.Length; ++i)
            hashCode.Add(tuple[i] is { } part ? part.GetType().IsValueType ? part is ITuple partTuple ? PartsHashCode(partTuple) : MadeInstance.IsStructure(part) ? MadeInstance.HashCodeOf(part) : 0 : ExpressionObserverOptions.CannotBeDisposed(part.GetType()) ? 0 : RuntimeHelpers.GetHashCode(part) : 0);
        return hashCode.ToHashCode();
    }

    /// <summary>
    /// Compares values of a type by <see cref="IsSameInstance{T}(T, T)"/>, for sets of the instances which still occur
    /// </summary>
    internal sealed class SameInstanceComparer<T> :
        IEqualityComparer<T>
    {
        internal static readonly SameInstanceComparer<T> Instance = new();

        public bool Equals(T? x, T? y) =>
            IsSameInstance(x, y);

        public int GetHashCode(T obj) =>
            HoldingOf<T>.Kind switch
            {
                Holding.Itself => obj is null ? 0 : MadeInstance.HashCodeOf(obj),
                Holding.Parts => obj is null ? 0 : PartsHashCode((ITuple)obj),
                Holding.Fields => FieldsHashCode(obj),
                _ => 0
            };

        static int FieldsHashCode(T obj)
        {
            var leaves = FieldsOf<T>.Leaves;
            var hashCode = new HashCode();
            for (var i = 0; i < leaves.Length; ++i)
                hashCode.Add(leaves[i](obj) is { } leaf && !ExpressionObserverOptions.CannotBeDisposed(leaf.GetType()) ? MadeInstance.HashCodeOf(leaf) : 0);
            return hashCode.ToHashCode();
        }
    }

    /// <summary>
    /// Determines whether a value kept is to be told apart from one taken in its place however the two compare, because it is a value a held slot made again let go of, which is retiring until it is disposed of, or a tuple a part of which holds one the same part of the one taken does not hold the very same: whoever compares the two takes the one taken, so that nothing keeps a value once it is disposed of; a value of a type which can hold nothing that could be disposed of is never retiring, and is neither boxed nor looked for
    /// </summary>
    internal static bool IsRetiring<T>(T kept, T taken) =>
        HoldingOf<T>.Kind switch
        {
            Holding.Itself => Volatile.Read(ref retiringCount) != 0 && kept is not null && !ReferenceEquals(kept, taken) && HoldsRetiring(kept, taken),
            Holding.Parts => Volatile.Read(ref retiringCount) != 0 && kept is not null && HoldsRetiring(kept, taken),
            Holding.Fields => Volatile.Read(ref retiringCount) != 0 && FieldsHoldRetiring(kept, taken),
            _ => false
        };

    /// <summary>
    /// Determines whether a reference a value of a structure kept holds is retiring where the same field of the one taken does not hold the very same, reading them without boxing either value
    /// </summary>
    static bool FieldsHoldRetiring<T>(T kept, T taken)
    {
        var leaves = FieldsOf<T>.Leaves;
        for (var i = 0; i < leaves.Length; ++i)
            if (leaves[i](kept) is { } leaf && !MadeInstance.IsSame(leaf, leaves[i](taken)) && IsRetiringItself(leaf))
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether the very value specified, or the structure it is a copy of, is retiring
    /// </summary>
    static bool IsRetiringItself(object value)
    {
        var hashCode = MadeInstance.HashCodeOf(value);
        if (StructureFields.AnyMayBeUnseen)
            return FindRetiringOutsideLock(value, hashCode) is not null;
        using (OwedInterrupts.EnterLeaf(retiringAccess))
            return retiring.Find(value, hashCode) is not null;
    }

    /// <summary>
    /// Yields the instance retiring which is the same as the value specified, or nothing where none is, holding no lock while the equality of a structure is asked
    /// </summary>
    static object? FindRetiringOutsideLock(object value, int hashCode)
    {
        object[] alike;
        using (OwedInterrupts.EnterLeaf(retiringAccess))
            alike = retiring.Alike(value, hashCode);
        for (var i = 0; i < alike.Length; ++i)
            if (MadeInstance.IsSame(alike[i], value))
                return alike[i];
        return null;
    }

    /// <summary>
    /// Determines whether a value kept is retiring, or is a tuple a part of which holds a retiring value the same part of the one taken does not hold the very same
    /// </summary>
    static bool HoldsRetiring(object kept, object? taken)
    {
        if (MadeInstance.IsSame(kept, taken))
            return false;
        if ((!kept.GetType().IsValueType || MadeInstance.IsStructure(kept)) && IsRetiringItself(kept))
            return true;
        if (kept is ITuple tuple)
            return PartsHoldRetiring(tuple, taken);
        if (!kept.GetType().IsValueType)
            return false;
        var leaves = BoxedLeavesOf(kept.GetType());
        var sameType = taken is not null && taken.GetType() == kept.GetType();
        for (var i = 0; i < leaves.Length; ++i)
            if (leaves[i](kept) is { } leaf && HoldsRetiring(leaf, sameType ? leaves[i](taken!) : null))
                return true;
        return false;
    }

    /// <summary>
    /// Determines whether a part of a tuple kept holds a retiring value the same part of the one taken does not hold the very same
    /// </summary>
    static bool PartsHoldRetiring(ITuple kept, object? taken)
    {
        var takenTuple = taken is ITuple tuple && taken.GetType() == kept.GetType() ? tuple : null;
        for (var i = 0; i < kept.Length; ++i)
            if (kept[i] is { } part && HoldsRetiring(part, takenTuple?[i]))
                return true;
        return false;
    }

    /// <summary>
    /// Marks a value a consumer took over from an observation as retiring, as the consumer lets go of it to dispose of it once its letting go has been announced, so that whoever compares it with the instance taking its place takes that one, however the two compare
    /// </summary>
    internal static void Retiring(object value)
    {
        var hashCode = MadeInstance.HashCodeOf(value);
        using (OwedInterrupts.EnterLeaf(retiringAccess))
            if (retiring.Add(value, hashCode))
                Interlocked.Increment(ref retiringCount);
    }

    /// <summary>
    /// Has a consumer take over a value which is retiring, so that the disposal waiting for it leaves it to the consumer, yielding the instance which was retiring and so was taken over, which of a structure can be another box than the one specified, or nothing where none was
    /// </summary>
    internal static object? Adopt(object value)
    {
        if (Volatile.Read(ref retiringCount) == 0)
            return null;
        var hashCode = MadeInstance.HashCodeOf(value);
        while (true)
        {
            var foundOutsideLock = StructureFields.AnyMayBeUnseen ? FindRetiringOutsideLock(value, hashCode) : null;
            using (OwedInterrupts.EnterLeaf(retiringAccess))
            {
                if ((StructureFields.AnyMayBeUnseen ? foundOutsideLock : retiring.Find(value, hashCode)) is not { } found)
                    return null;
                if (!retiring.Remove(found, hashCode))
                    continue;
                Interlocked.Decrement(ref retiringCount);
                if (adopted.Add(found))
                    Interlocked.Increment(ref adoptedCount);
                return found;
            }
        }
    }

    /// <summary>
    /// Lets go of a value as retiring, as it is disposed of, yielding whether it is still to be disposed of, which it is not where a consumer took it over
    /// </summary>
    internal static bool Retired(object? value)
    {
        if (value is null || Volatile.Read(ref retiringCount) == 0 && Volatile.Read(ref adoptedCount) == 0)
            return true;
        var hashCode = MadeInstance.HashCodeOf(value);
        using (OwedInterrupts.EnterLeaf(retiringAccess))
        {
            if (retiring.Remove(value, hashCode))
                Interlocked.Decrement(ref retiringCount);
            if (!adopted.Remove(value))
                return true;
            Interlocked.Decrement(ref adoptedCount);
            return false;
        }
    }

    /// <summary>
    /// Takes the values of a record waiting to be disposed of, leaving it none
    /// </summary>
    internal static DirectWaiting? TakeWaiting(object?[] record, int waitingSlot) =>
        waitingSlot < 0 ? null : Interlocked.Exchange(ref record[waitingSlot], DirectObservableExpression.Unresolved) as DirectWaiting;
}

/// <summary>
/// A value held slots made again replaced or found equal, waiting to be disposed of once what it took part in has been announced, with those added before it
/// </summary>
sealed class DirectWaiting(object value, DirectWaiting? next)
{
    internal readonly DirectWaiting? Next = next;
    internal readonly object Value = value;
}
