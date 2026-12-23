namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query over elements whose getters make another announcing object each time they are read shows what each element leads to now, holds no fault, tells of each value once and keeps a handler on nothing it has let go of, as one which observes each element does
/// </summary>
/// <remarks>
/// Every rank is distinct, so that an ordering by it has one answer. Each row checks what it holds against the ranks themselves, for a query which observes its elements directly and for one which observes each
/// </remarks>
[TestClass]
public class LinksMadeAfresh
{
    /// <summary>
    /// The handlers added to and removed from every object a row follows
    /// </summary>
    public sealed class Tally
    {
        int adds;
        int handlers;

        public int Adds =>
            Volatile.Read(ref adds);

        public int Handlers =>
            Volatile.Read(ref handlers);

        public void Added()
        {
            Interlocked.Increment(ref adds);
            Interlocked.Increment(ref handlers);
        }

        public void Removed() =>
            Interlocked.Decrement(ref handlers);
    }

    /// <summary>
    /// What an item is about: a rank which it announces changes to
    /// </summary>
    public sealed class Entity(int rank) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public int Rank
        {
            get => Volatile.Read(ref rank);
            set
            {
                Interlocked.Exchange(ref rank, value);
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (this)
                    handlers += value;
            }
            remove
            {
                lock (this)
                    handlers -= value;
            }
        }
    }

    public interface IRanked
    {
        int Rank { get; }
    }

    /// <summary>
    /// What an item leads to: the rank the entity had as the badge was made, or, where it passes on what the entity announces, the rank the entity has
    /// </summary>
    public sealed class Badge(Entity entity, Tally tally, bool passesOn) :
        INotifyPropertyChanged,
        IRanked
    {
        readonly Dictionary<PropertyChangedEventHandler, PropertyChangedEventHandler> passing = [];
        readonly int rank = entity.Rank;

        public bool AnnouncesAsListenedTo { get; init; }

        /// <summary>
        /// What is done, once, as a handler is about to be added
        /// </summary>
        public Action? Adding { get; set; }

        public int Rank =>
            passesOn ? entity.Rank : rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                var adding = Adding;
                Adding = null;
                adding?.Invoke();
                tally.Added();
                if (AnnouncesAsListenedTo)
                    value?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                if (!passesOn || value is null)
                    return;
                PropertyChangedEventHandler pass = (_, e) => value(this, e);
                lock (passing)
                    passing.Add(value, pass);
                entity.PropertyChanged += pass;
            }
            remove
            {
                tally.Removed();
                if (!passesOn || value is null)
                    return;
                PropertyChangedEventHandler? pass;
                lock (passing)
                    passing.Remove(value, out pass);
                entity.PropertyChanged -= pass;
            }
        }
    }

    /// <summary>
    /// What an item leads to a badge through, making another at each read unless it was given one
    /// </summary>
    public sealed class Crest(Entity entity, Tally tally) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        Badge? held;

        public Action? Adding { get; set; }

        public Badge Badge =>
            Volatile.Read(ref held) ?? new(entity, tally, false);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                var adding = Adding;
                Adding = null;
                adding?.Invoke();
                tally.Added();
                handlers += value;
            }
            remove
            {
                tally.Removed();
                handlers -= value;
            }
        }

        public void Lead(Badge to)
        {
            Volatile.Write(ref held, to);
            handlers?.Invoke(this, new PropertyChangedEventArgs(nameof(Badge)));
        }
    }

    /// <summary>
    /// A structure no other made is equal to
    /// </summary>
    public readonly struct Stamped(Entity entity, Tally tally, int stamp) :
        INotifyPropertyChanged,
        IRanked
    {
        readonly Entity entity = entity;
        readonly Tally tally = tally;

        public int Rank { get; } = entity.Rank;

        public int Stamp { get; } = stamp;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => tally.Added();
            remove => tally.Removed();
        }
    }

    /// <summary>
    /// A structure equal to every other of its type, whatever it announces through
    /// </summary>
    public readonly struct Alike(Entity entity) :
        INotifyPropertyChanged,
        IRanked,
        IEquatable<Alike>
    {
        readonly Entity entity = entity;

        public int Rank =>
            entity.Rank;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => entity.PropertyChanged += value;
            remove => entity.PropertyChanged -= value;
        }

        public bool Equals(Alike other) =>
            true;

        public override bool Equals(object? obj) =>
            obj is Alike;

        public override int GetHashCode() =>
            0;
    }

    public enum Leading
    {
        AfreshAndTheItemAnnounces,
        AfreshAndTheBadgePassesOn,
        AfreshAndBothAnnounce,
        AfreshAfterAChange,
        Held
    }

    public sealed class Item :
        INotifyPropertyChanged
    {
        public Item(Entity entity, Tally tally, Leading leading)
        {
            Entity = entity;
            this.leading = (int)leading;
            this.tally = tally;
            held = new(entity, tally, true);
            entity.PropertyChanged += (_, _) =>
            {
                if ((Leading)Volatile.Read(ref this.leading) is Leading.AfreshAndTheItemAnnounces or Leading.AfreshAndBothAnnounce or Leading.AfreshAfterAChange)
                    Announce();
            };
        }

        PropertyChangedEventHandler? handlers;
        Badge held;
        int leading;
        Badge? made;
        int madeFor;
        int reads;
        int stamp;
        readonly Tally tally;

        public bool AnnouncesAsListenedTo { get; set; }

        public Badge Badge
        {
            get
            {
                Interlocked.Increment(ref reads);
                var badge = (Leading)Volatile.Read(ref leading) switch
                {
                    Leading.AfreshAndTheItemAnnounces => new Badge(Entity, tally, false) { AnnouncesAsListenedTo = AnnouncesAsListenedTo },
                    Leading.AfreshAndTheBadgePassesOn or Leading.AfreshAndBothAnnounce => new Badge(Entity, tally, true),
                    Leading.AfreshAfterAChange => Made(),
                    _ => Volatile.Read(ref held)
                };
                Reading?.Invoke(this);
                return badge;
            }
        }

        public IRanked Boxed =>
            new Stamped(Entity, tally, Interlocked.Increment(ref stamp));

        public IRanked BoxedAlike =>
            new Alike(Entity);

        public Crest Crest
        {
            get
            {
                Interlocked.Increment(ref reads);
                return Volatile.Read(ref HeldCrest) ?? new(Entity, tally);
            }
        }

        public Entity Entity { get; set; }

        public Crest? HeldCrest;

        /// <summary>
        /// What is done as the badge is read, before it is yielded
        /// </summary>
        public Action<Item>? Reading { get; set; }

        public int Reads =>
            Volatile.Read(ref reads);

        public Badge B1 => new(Entity, tally, false);
        public Badge B2 => new(Entity, tally, false);
        public Badge B3 => new(Entity, tally, false);
        public Badge B4 => new(Entity, tally, false);
        public Badge B5 => new(Entity, tally, false);
        public Badge B6 => new(Entity, tally, false);
        public Badge B7 => new(Entity, tally, false);
        public Badge B8 => new(Entity, tally, false);
        public Badge B9 => new(Entity, tally, false);

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (tally)
                    handlers += value;
            }
            remove
            {
                lock (tally)
                    handlers -= value;
            }
        }

        public void Announce(string? name = null) =>
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(name));

        public void Lead(Leading to)
        {
            Volatile.Write(ref leading, (int)to);
            Announce(nameof(Badge));
        }

        public void Lead(Badge to, bool announces = true)
        {
            Volatile.Write(ref held, to);
            if (announces)
                Announce(nameof(Badge));
        }

        Badge Made()
        {
            lock (this)
            {
                var rank = Entity.Rank;
                if (made is null || madeFor != rank)
                {
                    made = new(Entity, tally, false);
                    madeFor = rank;
                }
                return made;
            }
        }
    }

    /// <summary>
    /// A query built over the items, with what it holds, what it should hold, and what it told of
    /// </summary>
    sealed class Built(IDisposable[] queries, Func<string> held, Func<IEnumerable<int>, string> expected, Func<Exception?> fault, List<string> heard) :
        IDisposable
    {
        public List<string> Heard { get; } = heard;

        public void Check(IEnumerable<int> ranks, string when)
        {
            Assert.IsNull(fault(), $"{when}: {fault()}");
            Assert.AreEqual(expected(ranks), held(), when);
        }

        public Exception? Fault =>
            fault();

        public string Held =>
            held();

        public void Dispose()
        {
            foreach (var query in queries)
                query.Dispose();
        }
    }

    static readonly string[] kinds = ["select", "where", "order by", "select of select"];

    static void AssertObserves(string kind, object query, bool directly)
    {
        if (kind != "order by")
        {
            ElementObservation.AssertObserves(query, directly);
            return;
        }
        var built = query.GetType().GetField("query", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(query) ?? query;
        Assert.AreEqual(directly, built.GetType().GetField("keyListeners", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(built) is not null, "whether the ordering observes its elements itself");
    }

    static Built Build(string kind, bool directly, IObservableCollectionQuery<Item> source, Expression<Func<Item, int>> rank)
    {
        var heard = new List<string>();
        Built Watch<T>(IObservableCollectionQuery<T> query, IDisposable observing, Func<T, int> shown, Func<IEnumerable<int>, IEnumerable<int>> expected)
        {
            AssertObserves(kind, observing, directly);
            query.CollectionChanged += (_, e) =>
            {
                lock (heard)
                    heard.Add($"{e.Action} [{string.Join(",", e.NewItems?.Cast<T>().Select(shown) ?? [])}] for {e.OldItems?.Count ?? 0}");
            };
            return new(ReferenceEquals(query, observing) ? [query] : [query, observing], () => string.Join(",", query.Select(shown)), ranks => string.Join(",", expected(ranks)), () => query.OperationFault, heard);
        }
        switch (kind)
        {
            case "select":
                var selected = source.ObserveSelect(rank);
                return Watch(selected, selected, held => held, ranks => ranks);
            case "where":
                var filtered = source.ObserveWhere(Expression.Lambda<Func<Item, bool>>(Expression.Equal(Expression.Modulo(rank.Body, Expression.Constant(2)), Expression.Constant(0)), rank.Parameters));
                return Watch(filtered, filtered, held => held.Entity.Rank, ranks => ranks.Where(one => one % 2 == 0));
            case "order by":
                var ordered = source.ObserveOrderBy(Expression.Lambda<Func<Item, IComparable>>(Expression.Convert(rank.Body, typeof(IComparable)), rank.Parameters));
                return Watch(ordered, ordered, held => held.Entity.Rank, ranks => ranks.OrderBy(one => one));
            default:
                var first = source.ObserveSelect(rank);
                return Watch(first.ObserveSelect(one => one * 10), first, held => held, ranks => ranks.Select(one => one * 10));
        }
    }

    static Expression<Func<Item, int>> Through(string link) =>
        link switch
        {
            "badge" => item => item.Badge.Rank,
            "crest" => item => item.Crest.Badge.Rank,
            "structure" => item => item.Boxed.Rank,
            _ => item => item.B1.Rank + item.B2.Rank * 0 + item.B3.Rank * 0 + item.B4.Rank * 0 + item.B5.Rank * 0 + item.B6.Rank * 0 + item.B7.Rank * 0 + item.B8.Rank * 0 + item.B9.Rank * 0
        };

    static (List<string> Heard, List<int> Handlers) Follow(string kind, bool directly, string link, Leading leading)
    {
        var tally = new Tally();
        var items = new ObservableCollection<Item>(Enumerable.Range(1, 4).Select(rank => new Item(new Entity(rank * 10), tally, leading)));
        var handlers = new List<int>();
        List<string> heard;
        using (var source = ElementObservation.Observer(directly).ObserveReadOnlyList(items))
        using (var built = Build(kind, directly, source, Through(link)))
        {
            heard = built.Heard;
            void Check(string when)
            {
                built.Check(items.Select(item => item.Entity.Rank), when);
                handlers.Add(tally.Handlers);
            }
            Check("as built");
            for (var step = 1; step <= 12; ++step)
            {
                items[step % 4].Entity.Rank = step * 7 + 1;
                Check($"after change {step}");
            }
            items.Add(new(new Entity(500), tally, leading));
            Check("after an addition");
            items[4].Entity.Rank = 3;
            Check("after a change of what was added");
            items.RemoveAt(1);
            Check("after a removal");
        }
        Assert.AreEqual(0, tally.Handlers, "a handler was left behind");
        return (heard, handlers);
    }

    [TestMethod]
    [DataRow("select")]
    [DataRow("where")]
    [DataRow("order by")]
    [DataRow("select of select")]
    public void WhatEachElementLeadsToIsShownAsAnObservationOfEachShowsIt(string kind)
    {
        foreach (var (link, leading) in Enum.GetValues<Leading>().Select(leading => ("badge", leading)).Concat([("crest", Leading.AfreshAndTheItemAnnounces), ("structure", Leading.AfreshAndTheItemAnnounces), ("nine badges", Leading.AfreshAndTheItemAnnounces)]))
        {
            var apart = Follow(kind, false, link, leading);
            var directly = Follow(kind, true, link, leading);
            Assert.AreEqual(string.Join("; ", apart.Heard), string.Join("; ", directly.Heard), $"{link}, {leading}: what was told of");
            Assert.AreEqual(string.Join(",", apart.Handlers), string.Join(",", directly.Handlers), $"{link}, {leading}: the handlers there were");
        }
    }

    [TestMethod]
    [DataRow("badge", Leading.AfreshAndTheItemAnnounces, 2)]
    [DataRow("badge", Leading.AfreshAndTheBadgePassesOn, 2)]
    [DataRow("badge", Leading.AfreshAfterAChange, 2)]
    [DataRow("badge", Leading.Held, 1)]
    [DataRow("crest", Leading.AfreshAndTheItemAnnounces, 3)]
    public void AChangeReadsWhatIsMadeAfreshNoMoreThanItNeeds(string link, Leading leading, int reads)
    {
        foreach (var kind in kinds)
        {
            var item = new Item(new Entity(1), new Tally(), leading);
            using var source = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
            using var built = Build(kind, true, source, Through(link));
            var arriving = item.Reads;
            item.Entity.Rank = 2;
            built.Check([2], kind);
            var changing = item.Reads - arriving;
            item.Entity.Rank = 4;
            Assert.AreEqual((reads, reads), (changing, item.Reads - arriving - changing), kind);
        }
    }

    /// <summary>
    /// A handler which leads each change to the next, as far as the last a line of evaluations allows, is followed all the way though each evaluation finds the link moved
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ChangesLedByAHandlerAreFollowedThoughEachMovesTheLink(bool directly)
    {
        var item = new Item(new Entity(1), new Tally(), Leading.AfreshAndTheItemAnnounces);
        using var source = ElementObservation.Observer(directly).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
        using var built = source.ObserveSelect(one => one.Badge.Rank);
        built.CollectionChanged += (_, _) =>
        {
            if (item.Entity.Rank < 8)
                ++item.Entity.Rank;
        };
        item.Entity.Rank = 2;
        Assert.IsNull(built.OperationFault, $"{built.OperationFault}");
        Assert.AreEqual(8, built[0]);
    }

    /// <summary>
    /// An element which announces a change to what it reads during every evaluation ends in the fault which says so, whatever it leads to
    /// </summary>
    [TestMethod]
    [DataRow("select", Leading.AfreshAndTheItemAnnounces)]
    [DataRow("select", Leading.Held)]
    [DataRow("where", Leading.AfreshAndTheItemAnnounces)]
    [DataRow("where", Leading.Held)]
    [DataRow("order by", Leading.AfreshAndTheItemAnnounces)]
    [DataRow("order by", Leading.Held)]
    public void AnElementWhichAnnouncesDuringEveryEvaluationIsStillHeldAsFaulted(string kind, Leading leading)
    {
        var item = new Item(new Entity(2), new Tally(), leading);
        using var source = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
        using var built = Build(kind, true, source, Through("badge"));
        item.Reading = one => one.Announce(nameof(Item.Badge));
        item.Entity.Rank = 4;
        item.Announce(nameof(Item.Badge));
        StringAssert.Contains(built.Fault?.ToString(), "or something read through it announced a change to a member read during every evaluation");
        item.Reading = null;
        item.Entity.Rank = 6;
        built.Check([6], "once it no longer announces as it is read");
    }

    /// <summary>
    /// Where it is what the element leads to, made afresh at each read, which announces each time it is listened to, the fault doesn't say that the element did
    /// </summary>
    [TestMethod]
    public void WhatIsMadeAfreshAndAnnouncesAsItIsListenedToIsNotBlamedOnItsElement()
    {
        foreach (var kind in kinds)
        {
            var item = new Item(new Entity(2), new Tally(), Leading.AfreshAndTheItemAnnounces);
            using var source = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
            using var built = Build(kind, true, source, Through("badge"));
            item.AnnouncesAsListenedTo = true;
            item.Entity.Rank = 4;
            StringAssert.Contains(built.Fault?.ToString(), "or something read through it announced a change to a member read during every evaluation");
            item.AnnouncesAsListenedTo = false;
            item.Entity.Rank = 6;
            built.Check([6], $"{kind}, once it no longer announces as it is listened to");
        }
    }

    /// <summary>
    /// A change made while the element is read is taken, whichever read it comes in
    /// </summary>
    [TestMethod]
    public void AChangeMadeDuringAnEvaluationIsTaken()
    {
        foreach (var directly in (bool[])[false, true])
            foreach (var kind in kinds)
                foreach (var leading in Enum.GetValues<Leading>())
                    for (var read = 1; read <= 3; ++read)
                    {
                        var item = new Item(new Entity(1), new Tally(), leading);
                        var left = read;
                        item.Reading = one =>
                        {
                            if (--left == 0)
                                one.Entity.Rank = 12;
                        };
                        using var source = ElementObservation.Observer(directly).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
                        using var built = Build(kind, directly, source, Through("badge"));
                        built.Check([item.Entity.Rank], $"{kind}, {leading}, read {read} as built");
                        left = read;
                        item.Entity.Rank = 5;
                        built.Check([item.Entity.Rank], $"{kind}, {leading}, read {read} of a change");
                        item.Entity.Rank = 6;
                        built.Check([item.Entity.Rank], $"{kind}, {leading}, read {read}, afterward");
                    }
    }

    /// <summary>
    /// Where a link moves again as it is being followed, what it led to first is let go of and what it leads to is followed, whether or not the move was announced
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALinkMovedBetweenItsReadAndItsFollowingIsFollowedWhereItWent(bool announces)
    {
        foreach (var kind in kinds)
        {
            var tally = new Tally();
            var item = new Item(new Entity(1), tally, Leading.Held);
            using var source = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
            using (var built = Build(kind, true, source, Through("badge")))
            {
                var last = new Entity(6);
                item.Lead(new Badge(new Entity(4), tally, true)
                {
                    Adding = () =>
                    {
                        item.Entity = last;
                        item.Lead(new Badge(last, tally, true), announces);
                    }
                });
                built.Check([6], kind);
                last.Rank = 8;
                built.Check([8], $"{kind}, after a change of where it went");
                Assert.AreEqual(1, tally.Handlers, kind);
            }
            Assert.AreEqual(0, tally.Handlers, kind);
        }
    }

    /// <summary>
    /// Where what an element leads to moves on just before it is listened to, and what it moves on to changes just before that is listened to, neither of which anything heard, the value shown is still the one there is
    /// </summary>
    [TestMethod]
    public void ALinkBehindALinkMovedBeforeEitherWasHeardIsReadOnceItIs()
    {
        foreach (var kind in kinds)
        {
            var tally = new Tally();
            var first = new Entity(1);
            var item = new Item(first, tally, Leading.Held);
            item.HeldCrest = new(first, tally);
            item.HeldCrest.Lead(new Badge(first, tally, true));
            using var source = ElementObservation.Observer(true).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
            using (var built = Build(kind, true, source, Through("crest")))
            {
                var last = new Entity(4);
                var crest = new Crest(last, tally);
                crest.Lead(new Badge(new Entity(2), tally, true));
                crest.Adding = () => crest.Lead(new Badge(last, tally, true) { Adding = () => last.Rank = 6 });
                item.Entity = last;
                item.HeldCrest = crest;
                item.Announce(nameof(Item.Crest));
                built.Check([6], kind);
                last.Rank = 8;
                built.Check([8], $"{kind}, after a change of where it went");
                Assert.AreEqual(2, tally.Handlers, kind);
            }
            Assert.AreEqual(0, tally.Handlers, kind);
        }
    }

    /// <summary>
    /// A link to a structure equal to the one followed, which announces through another object, is followed where it leads now
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnEqualStructureWhichAnnouncesThroughAnotherObjectIsFollowed(bool directly)
    {
        foreach (var kind in kinds)
        {
            var item = new Item(new Entity(1), new Tally(), Leading.Held);
            using var source = ElementObservation.Observer(directly).ObserveReadOnlyList(new ObservableCollection<Item>([item]));
            using var built = Build(kind, directly, source, one => one.BoxedAlike.Rank);
            item.Entity = new(2);
            item.Announce(nameof(Item.BoxedAlike));
            built.Check([2], kind);
            item.Entity.Rank = 8;
            built.Check([8], $"{kind}, after a change of where it leads now");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomChangesOfElementsLeadingEveryWayAreShown(bool directly)
    {
        for (var seed = 1; seed <= 60; ++seed)
        {
            var random = new Random(seed);
            var tally = new Tally();
            var next = 0;
            var leadings = Enum.GetValues<Leading>();
            int Rank() => random.Next(1, 1000) * 1000 + ++next;
            Item Make() => new(new Entity(Rank()), tally, leadings[random.Next(leadings.Length)]);
            var items = new ObservableCollection<Item>(Enumerable.Range(0, 5).Select(_ => Make()));
            using (var source = ElementObservation.Observer(directly).ObserveReadOnlyList(items))
            {
                var built = kinds.Select(kind => Build(kind, directly, source, Through("badge"))).Append(Build("select", directly, source, Through("crest"))).ToArray();
                for (var step = 0; step < 40; ++step)
                {
                    var at = random.Next(items.Count);
                    switch (random.Next(items.Count < 3 ? 6 : 8))
                    {
                        case < 4:
                            items[at].Entity.Rank = Rank();
                            break;
                        case 4:
                            items[at].Lead(leadings[random.Next(leadings.Length)]);
                            break;
                        case 5:
                            items.Insert(at, Make());
                            break;
                        case 6:
                            items.RemoveAt(at);
                            break;
                        default:
                            items.Move(at, random.Next(items.Count));
                            break;
                    }
                    for (var i = 0; i < built.Length - 1; ++i)
                        built[i].Check(items.Select(item => item.Entity.Rank), $"seed {seed}, step {step}, {kinds[i]}");
                    Assert.IsNull(built[^1].Fault);
                }
                foreach (var one in built)
                    one.Dispose();
            }
            Assert.AreEqual(0, tally.Handlers, $"seed {seed}: a handler was left behind");
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TwoThreadsChangingWhatElementsLeadToEndWithWhatThereIs(bool directly)
    {
        for (var round = 1; round <= 40; ++round)
        {
            var tally = new Tally();
            var leadings = Enum.GetValues<Leading>();
            var items = new ObservableCollection<Item>(Enumerable.Range(0, 3).Select(at => new Item(new Entity(at + 1), tally, leadings[(at + round) % leadings.Length])));
            using (var source = ElementObservation.Observer(directly).ObserveReadOnlyList(items))
            {
                var built = kinds.Select(kind => Build(kind, directly, source, Through("badge"))).ToArray();
                using var start = new Barrier(2);
                var threads = Enumerable.Range(0, 2).Select(which => Task.Factory.StartNew(() =>
                {
                    var random = new Random(round * 2 + which);
                    start.SignalAndWait();
                    for (var step = 1; step <= 60; ++step)
                    {
                        var item = items[random.Next(items.Count)];
                        if (random.Next(3) == 0)
                            item.Lead(leadings[random.Next(leadings.Length)]);
                        else
                            item.Entity.Rank = (random.Next(1000) * 1000 + step) * 2 + which;
                    }
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
                Assert.IsTrue(Task.WaitAll(threads, TimeSpan.FromSeconds(60)), "the threads never finished");
                for (var at = 0; at < items.Count; ++at)
                    items[at].Entity.Rank = at * 11 + round;
                foreach (var one in built)
                {
                    one.Check(items.Select(item => item.Entity.Rank), $"round {round}");
                    one.Dispose();
                }
            }
            Assert.AreEqual(0, tally.Handlers, $"round {round}: a handler was left behind");
        }
    }
}
