namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// A node of the graph which makes a value again equal to the one it holds keeps the one it holds, announces nothing, and disposes of the one it made again where it disposes of its values, unless that is the very instance it holds
/// </summary>
[TestClass]
public class EqualRemadeValues
{
    /// <summary>
    /// A disposable equal to any other whose rank falls in the same ten, which counts how many times it was disposed of
    /// </summary>
    public sealed class Banded :
        IDisposable
    {
        public Banded(int rank)
        {
            Rank = rank;
            Made.Enqueue(this);
        }

        public static ConcurrentQueue<Banded> Made { get; } = new();

        static readonly Banded cached = new(-1);

        int disposed;

        public int Disposed =>
            Volatile.Read(ref disposed);

        public int Rank { get; }

        public static int CachedCalls;

        public static Banded Cached(int rank)
        {
            Interlocked.Increment(ref CachedCalls);
            return cached;
        }

        internal static ThrownOnPurpose? ThrowsOnDispose { get; set; }

        public void Dispose()
        {
            Interlocked.Increment(ref disposed);
            if (ThrowsOnDispose is { } onPurpose)
            {
                throw onPurpose.Keep(new InvalidOperationException("the value threw as it was disposed of"), this);
            }
        }

        public override bool Equals(object? obj) =>
            obj is Banded other && other.Rank / 10 == Rank / 10;

        public override int GetHashCode() =>
            Rank / 10;

        public static Banded Make(int rank) =>
            new(rank);
    }

    /// <summary>
    /// A resource a lease of it releases, which counts how many times it was released
    /// </summary>
    public sealed class Slot
    {
        int released;

        public int Released =>
            Volatile.Read(ref released);

        public void Release() =>
            Interlocked.Increment(ref released);
    }

    /// <summary>
    /// A disposable struct leasing a slot, equal to another leasing the same slot, which releases the slot as it is disposed of; its default leases nothing
    /// </summary>
    public readonly struct Lease(Slot slot) :
        IDisposable
    {
        public Slot? Slot { get; } = slot;

        public void Dispose() =>
            Slot?.Release();

        public static Lease For(int rank) =>
            new(slots[rank / 10]);
    }

    static readonly Slot[] slots = [new(), new(), new()];

    /// <summary>
    /// An object announcing each change of its rank
    /// </summary>
    public sealed class Ranked :
        INotifyPropertyChanged
    {
        int rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public Banded Band(int rank) =>
            new(rank);
    }

    static ExpressionObserver Graph() =>
        new(new ExpressionObserverOptions { UseObservationAcceleration = false });

    static void AssertTheValueMadeAgainIsDisposedOfAndTheHeldOneKept(Expression<Func<Ranked, Banded>> lambda)
    {
        var ranked = new Ranked { Rank = 11 };
        using var observation = Graph().Observe(lambda, ranked);
        var held = observation.Evaluation.Result!;
        var madeBefore = Banded.Made.Count;
        var announced = 0;
        observation.PropertyChanged += (_, _) => ++announced;
        ranked.Rank = 12;
        Assert.AreSame(held, observation.Evaluation.Result, "the observation does not hold the value it held, though the value made again is equal to it");
        Assert.AreEqual(0, held.Disposed, "the value the observation holds was disposed of");
        Assert.AreEqual(0, announced, "the observation announced a change, though the value made again is equal to the one it holds");
        var madeAgain = Banded.Made.Skip(madeBefore).ToList();
        Assert.AreEqual(1, madeAgain.Count, "the observation did not make its value again once, so this row does not try what it is for");
        Assert.IsTrue(madeAgain[0].Equals(held) && !ReferenceEquals(madeAgain[0], held), "the value made again is not a distinct instance equal to the one held, so this row does not try what it is for");
        Assert.AreEqual(1, madeAgain[0].Disposed, "the value the observation made again and set aside was not disposed of once");
    }

    [TestMethod]
    public void AConstructionMadeAgainEqualIsDisposedOfAndTheHeldValueKept() =>
        AssertTheValueMadeAgainIsDisposedOfAndTheHeldOneKept(ranked => new Banded(ranked.Rank));

    [TestMethod]
    public void AMethodsValueMadeAgainEqualIsDisposedOfAndTheHeldValueKept() =>
        AssertTheValueMadeAgainIsDisposedOfAndTheHeldOneKept(ranked => Banded.Make(ranked.Rank));

    [TestMethod]
    public void ACachedInstanceReturnedAgainIsNotDisposedOf()
    {
        var ranked = new Ranked { Rank = 11 };
        using var observation = Graph().Observe(ranked => Banded.Cached(ranked.Rank), ranked);
        var held = observation.Evaluation.Result!;
        var callsBefore = Volatile.Read(ref Banded.CachedCalls);
        ranked.Rank = 12;
        ranked.Rank = 13;
        Assert.AreEqual(2, Volatile.Read(ref Banded.CachedCalls) - callsBefore, "the observation did not call the method again for each change, so this row does not try what it is for");
        Assert.AreSame(held, observation.Evaluation.Result, "the observation does not hold the cached instance");
        Assert.AreEqual(0, held.Disposed, "the cached instance, returned again, was disposed of while held");
    }

    [TestMethod]
    public void AStructMadeAgainEqualToTheOneHeldIsNotDisposedOf()
    {
        var ranked = new Ranked { Rank = 11 };
        using var observation = Graph().Observe(ranked => Lease.For(ranked.Rank), ranked);
        Assert.IsNull(observation.Evaluation.Fault, $"the observation faulted, so this row does not try what it is for: {observation.Evaluation.Fault}");
        var slot = observation.Evaluation.Result.Slot;
        var releasedBefore = slot!.Released;
        ranked.Rank = 12;
        Assert.AreSame(slot, observation.Evaluation.Result.Slot, "the observation does not hold a lease of the same slot, so this row does not try what it is for");
        Assert.AreEqual(releasedBefore, slot.Released, "a lease made again equal to the one held released the slot the held lease still leases");
    }

    [TestMethod]
    public void WhatDisposingAValueMadeAgainEqualThrowsReachesTheChangeAndIsNotTakenForAFault()
    {
        var ranked = new Ranked { Rank = 11 };
        using var observation = Graph().Observe(ranked => new Banded(ranked.Rank), ranked);
        var held = observation.Evaluation.Result!;
        Exception? thrown = null;
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ValueDisposal);
        using var reported = onPurpose.Expect();
        Banded.ThrowsOnDispose = onPurpose;
        try
        {
            ranked.Rank = 12;
        }
        catch (InvalidOperationException ex)
        {
            thrown = ex;
        }
        finally
        {
            Banded.ThrowsOnDispose = null;
        }
        onPurpose.AssertReported(reported, thrown, "the change", 1);
        Assert.IsNull(observation.Evaluation.Fault, "the observation took what disposing the value made again threw for its own fault");
        Assert.AreSame(held, observation.Evaluation.Result, "the observation does not hold the value it held");
    }

    [TestMethod]
    public void AValueMadeAgainEqualByAMethodNotDeclaredDisposingItIsNotDisposedOf()
    {
        var ranked = new Ranked { Rank = 11 };
        using var observation = Graph().Observe(ranked => ranked.Band(ranked.Rank), ranked);
        var held = observation.Evaluation.Result!;
        var madeBefore = Banded.Made.Count;
        ranked.Rank = 12;
        var madeAgain = Banded.Made.Skip(madeBefore).ToList();
        Assert.AreEqual(1, madeAgain.Count, "the method was not called again once, so this row does not try what it is for");
        Assert.IsTrue(madeAgain[0].Equals(held) && !ReferenceEquals(madeAgain[0], held), "the method did not return a distinct instance equal to the one held, so this row does not try what it is for");
        Assert.AreSame(held, observation.Evaluation.Result, "the observation does not hold the value it held");
        Assert.AreEqual(0, madeAgain[0].Disposed, "the observation disposed of a value it did not create");
    }
}
