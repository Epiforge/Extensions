namespace Epiforge.Extensions.Expressions.Tests.Observable;

/// <summary>
/// An observation which reads through several links, one of which is replaced as what it leads to is read, before the object holding it is listened to, follows what the link leads to now, evaluating again for links which move as many times as the lambda has links and no more
/// </summary>
[TestClass]
public class LinksReplacedAsTheyAreRead
{
    static readonly TimeSpan bound = TimeSpan.FromSeconds(20);

    /// <summary>
    /// An object which announces its changes, counts its handlers, and does something each time its value is read, once the value to be yielded is known
    /// </summary>
    public sealed class Node(int value) :
        INotifyPropertyChanged
    {
        Node? child;
        PropertyChangedEventHandler? handlers;
        int value = value;

        public Node? Child
        {
            get => Volatile.Read(ref child);
            set
            {
                Volatile.Write(ref child, value);
                Announce(nameof(Child));
            }
        }

        public int Disposed { get; set; }

        public int Handlers =>
            Volatile.Read(ref handlers)?.GetInvocationList().Length ?? 0;

        public bool IsOn =>
            true;

        public int Made { get; set; }

        public Action<Node>? Reading { get; set; }

        public int Value
        {
            get
            {
                var read = Volatile.Read(ref value);
                Reading?.Invoke(this);
                return read;
            }
            set
            {
                Volatile.Write(ref this.value, value);
                Announce(nameof(Value));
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

        void Announce(string name) =>
            Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(name));

        public Node Reached(int links)
        {
            var reached = this;
            for (var link = 0; link < links; ++link)
                reached = reached.Child!;
            return reached;
        }
    }

    /// <summary>
    /// A value which counts, on what it was made from, how many were made and how many disposed of
    /// </summary>
    public sealed class Kept :
        IDisposable
    {
        public Kept(Node from)
        {
            this.from = from;
            ++from.Made;
        }

        readonly Node from;

        public int Nothing =>
            0;

        public void Dispose() =>
            ++from.Disposed;
    }

    /// <summary>
    /// What a root leads to, another being made at each read
    /// </summary>
    public interface IStep
    {
        IStep Child { get; }

        int Value { get; }
    }

    /// <summary>
    /// What was made for the reads of a root: how many evaluations read a value, what was made last at each depth, and what is listened to
    /// </summary>
    public sealed class Tally
    {
        readonly List<(int Depth, int Stamp)> followed = [];
        readonly Dictionary<int, int> lastMade = [];
        int stamp;

        public int Adds { get; private set; }

        public bool EqualityThrows { get; set; }

        public int Evaluations { get; set; }

        public string Followed =>
            string.Join(", ", followed.OrderBy(one => one));

        public string LastMade =>
            string.Join(", ", lastMade.OrderBy(pair => pair.Key).Select(pair => (pair.Key, pair.Value)));

        public Action? Reading { get; set; }

        public int Value { get; set; } = 1;

        public void Add(int depth, int stamp)
        {
            ++Adds;
            followed.Add((depth, stamp));
        }

        public int Read()
        {
            ++Evaluations;
            Reading?.Invoke();
            return Value;
        }

        public void Remove(int depth, int stamp) =>
            Assert.IsTrue(followed.Remove((depth, stamp)), "a handler was removed from what had none");

        public int Stamp(int depth) =>
            lastMade[depth] = ++stamp;
    }

    public sealed class Fresh(Tally tally, int depth) :
        INotifyPropertyChanged,
        IStep
    {
        readonly int stamp = tally.Stamp(depth);

        public IStep Child =>
            new Fresh(tally, depth + 1);

        public int Value =>
            tally.Read();

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => tally.Add(depth, stamp);
            remove => tally.Remove(depth, stamp);
        }
    }

    /// <summary>
    /// A structure equal to those of its depth with its stamp, which is that of no other where it is told apart
    /// </summary>
    public readonly struct Boxed(Tally tally, int depth, bool isToldApart) :
        IEquatable<Boxed>,
        INotifyPropertyChanged,
        IStep
    {
        readonly int depth = depth;
        readonly bool isToldApart = isToldApart;
        readonly int stamp = isToldApart ? tally.Stamp(depth) : 0;
        readonly Tally tally = tally;

        public IStep Child =>
            new Boxed(tally, depth + 1, isToldApart);

        public int Value =>
            tally.Read();

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => tally.Add(depth, stamp);
            remove => tally.Remove(depth, stamp);
        }

        public bool Equals(Boxed other) =>
            tally.EqualityThrows ? throw new InvalidOperationException("the equality throws") : depth == other.depth && stamp == other.stamp;

        public override bool Equals(object? obj) =>
            obj is Boxed other && Equals(other);

        public override int GetHashCode() =>
            HashCode.Combine(depth, stamp);
    }

    public sealed class Root(Func<IStep> child) :
        INotifyPropertyChanged
    {
        int count;

        public IStep Child =>
            child();

        public int Count
        {
            get => count;
            set
            {
                count = value;
                Announce(nameof(Count));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Announce(string name) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    sealed class ByValue :
        IEqualityComparer<int>
    {
        public bool Equals(int x, int y) =>
            x == y;

        public int GetHashCode(int obj) =>
            obj;
    }

    /// <summary>
    /// What a consumer has built, which shows one value
    /// </summary>
    sealed class Built(Func<(Exception? Fault, int Value)> shown, Func<int> told, IDisposable[] built) :
        IDisposable
    {
        public (Exception? Fault, int Value) Shown =>
            shown();

        public int Told =>
            told();

        public void Dispose()
        {
            foreach (var one in built)
                one.Dispose();
        }
    }

    const string grouping = "grouping by a comparer";
    const string observing = "projection which observes its elements itself";
    const string projection = "projection";
    const string single = "single";

    static Built Build<T>(string kind, Expression<Func<T, int>> lambda, T subject)
        where T : class
    {
        var observer = new ExpressionObserver(new ExpressionObserverOptions { ObservesElementsDirectly = kind is observing });
        var told = 0;
        if (kind is single)
        {
            var observation = observer.Observe(lambda, subject);
            observation.PropertyChanged += (_, _) => ++told;
            return new(() => observation.Evaluation, () => told, [observation]);
        }
        var source = new CollectionObserver(observer).ObserveReadOnlyList(new ObservableCollection<T>([subject]));
        if (kind is grouping)
        {
            var groups = source.ObserveGroupBy(lambda, new ByValue());
            groups.CollectionChanged += (_, _) => ++told;
            return new(() => (groups.OperationFault, groups.Select(group => group.Key).SingleOrDefault()), () => told, [groups, source]);
        }
        var query = source.ObserveSelect(lambda);
        query.CollectionChanged += (_, _) => ++told;
        return new(() => (query.OperationFault, query.SingleOrDefault()), () => told, [query, source]);
    }

    static Node Chain(int links, int value, Action<Node> reading)
    {
        var chain = new Node(value) { Reading = reading };
        for (var link = 0; link < links; ++link)
            chain = new Node(0) { Child = chain };
        return chain;
    }

    static Expression<Func<Node, int>> Through(int links) =>
        links switch
        {
            1 => root => root.Child!.Value,
            2 => root => root.Child!.Child!.Value,
            _ => root => root.Child!.Child!.Child!.Value
        };

    static Expression<Func<Node, int>> ThroughWhereOn(int links) =>
        links switch
        {
            1 => root => root.IsOn ? root.Child!.Value : 0,
            2 => root => root.IsOn ? root.Child!.Child!.Value : 0,
            _ => root => root.IsOn ? root.Child!.Child!.Child!.Value : 0
        };

    static Expression<Func<Root, int>> ThroughSteps(int links) =>
        links switch
        {
            1 => root => root.Child.Value + root.Count * 0,
            2 => root => root.Child.Child.Value + root.Count * 0,
            _ => root => root.Child.Child.Child.Value + root.Count * 0
        };

    static void Do(bool elsewhere, Action action)
    {
        if (!elsewhere)
        {
            action();
            return;
        }
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        Assert.IsTrue(thread.Join(bound), "the other thread never finished");
    }

    static void AssertFollows(Built built, Node root, int links, int due, string when)
    {
        Assert.AreEqual((null, due), built.Shown, when);
        root.Reached(links).Value = 70;
        Assert.AreEqual((null, 70), built.Shown, $"{when}, after a change of the value");
        for (var link = links; link > 0; --link)
        {
            var left = root.Reached(link);
            root.Reached(link - 1).Child = Chain(links - link, 80 + link, _ => { });
            Assert.AreEqual((null, 80 + link), built.Shown, $"{when}, after a change of link {link}");
            Assert.AreEqual(0, left.Handlers, $"{when}: what link {link} led to is still listened to");
        }
        root.Reached(links).Value = 90;
        Assert.AreEqual((null, 90), built.Shown, $"{when}, after a change of the last value");
    }

    static IEnumerable<object[]> Replacements =>
        from kind in new[] { single, projection, grouping, observing }
        from links in new[] { 1, 2, 3 }
        from elsewhere in new[] { false, true }
        from throws in new[] { false, true }
        select new object[] { kind, links, elsewhere, throws };

    /// <summary>
    /// Whichever link is replaced, during whichever evaluation, by the thread reading or by one it waits for, and whether or not the read then throws, what the links lead to now is shown and followed
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Replacements))]
    public void WhatALinkIsGivenAsItIsReadThroughIsFollowed(string kind, int links, bool elsewhere, bool throws)
    {
        foreach (var asBuilt in new[] { true, false })
            for (var replaced = 1; replaced <= links; ++replaced)
                for (var read = 1; read <= links + 1; ++read)
                {
                    var left = 0;
                    var due = 10;
                    var link = replaced;
                    Node root = null!;
                    Node? before = null;
                    void reading(Node _)
                    {
                        if (left == 0 || --left != 0)
                            return;
                        due = 20;
                        before = root.Reached(link);
                        Do(elsewhere, () => root.Reached(link - 1).Child = Chain(links - link, 20, reading));
                        if (throws)
                            throw new InvalidOperationException("the read throws");
                    }
                    root = Chain(links, asBuilt ? 10 : 1, reading);
                    if (asBuilt)
                        left = read;
                    using (var built = Build(kind, Through(links), root))
                    {
                        if (!asBuilt)
                        {
                            Assert.AreEqual((null, 1), built.Shown);
                            left = read;
                            root.Child = Chain(links - 1, 10, reading);
                        }
                        left = 0;
                        Assert.IsTrue(read > 1 || before is not null, "nothing was replaced, so this row does not try what it is for");
                        AssertFollows(built, root, links, due, $"link {replaced} replaced in read {read}, {(asBuilt ? "as built" : "after a change")}");
                        Assert.AreEqual(0, before?.Handlers ?? 0, "what was replaced is still listened to");
                    }
                    for (var at = 0; at <= links; ++at)
                        Assert.AreEqual(0, root.Reached(at).Handlers, "a handler was left behind");
                }
    }

    static IEnumerable<object[]> Successions =>
        from kind in new[] { single, projection, grouping, observing }
        from links in new[] { 1, 2, 3 }
        from inAnOperandNotAlwaysEvaluated in new[] { false, true }
        select new object[] { kind, links, inAnOperandNotAlwaysEvaluated };

    /// <summary>
    /// Each evaluation replaces a link one deeper than the last did, whose holder nothing listens to yet, and the one after them changes the value it has just read, so that as many evaluations are needed as there are links, and one more
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Successions))]
    public void ALinkReplacedDuringEachEvaluationIsFollowed(string kind, int links, bool inAnOperandNotAlwaysEvaluated)
    {
        foreach (var asBuilt in new[] { true, false })
        {
            var link = 0;
            Node root = null!;
            void reading(Node read)
            {
                if (link == 0 || link > links + 1)
                    return;
                var replacing = link++;
                if (replacing <= links)
                    root.Reached(replacing - 1).Child = Chain(links - replacing, 10 + replacing, reading);
                else
                    read.Value = 20;
            }
            root = Chain(links, 1, reading);
            var first = inAnOperandNotAlwaysEvaluated && asBuilt ? 1 : 2;
            if (asBuilt)
                link = first;
            using var built = Build(kind, inAnOperandNotAlwaysEvaluated ? ThroughWhereOn(links) : Through(links), root);
            if (!asBuilt)
            {
                Assert.AreEqual((null, 1), built.Shown);
                link = first;
                root.Child = Chain(links - 1, 2, reading);
            }
            Assert.AreEqual(links + 2, link, "not every evaluation replaced something, so this row does not try what it is for");
            AssertFollows(built, root, links, 20, asBuilt ? "as built" : "after a change");
        }
    }

    /// <summary>
    /// A change is told of once, however many evaluations it takes
    /// </summary>
    [TestMethod]
    [DataRow(single, 1)]
    [DataRow(single, 2)]
    [DataRow(single, 3)]
    [DataRow(projection, 1)]
    [DataRow(projection, 2)]
    [DataRow(projection, 3)]
    public void AChangeIsToldOfOnceHoweverManyEvaluationsItTakes(string kind, int links)
    {
        var link = 0;
        var evaluations = 0;
        Node root = null!;
        void reading(Node read)
        {
            ++evaluations;
            if (link == 0 || link > links + 1)
                return;
            var replacing = link++;
            if (replacing <= links)
                root.Reached(replacing - 1).Child = Chain(links - replacing, 10 + replacing, reading);
            else
                read.Value = 20;
        }
        root = Chain(links, 1, reading);
        using var built = Build(kind, Through(links), root);
        evaluations = 0;
        link = 2;
        root.Child = Chain(links - 1, 2, reading);
        Assert.AreEqual((null, 20), built.Shown);
        Assert.AreEqual(links + 1, evaluations);
        Assert.AreEqual(1, built.Told, "the change was not told of once");
    }

    /// <summary>
    /// A change of a link which leads to the same object at each read has the lambda evaluated twice, however many links it has, and one of the value once
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AnOrdinaryChangeEvaluatesNoMoreThanItNeeds(int links)
    {
        for (var link = 1; link <= links; ++link)
        {
            var evaluations = 0;
            var root = Chain(links, 1, _ => ++evaluations);
            using var built = Build(single, Through(links), root);
            Assert.AreEqual(2, evaluations, "as built");
            root.Reached(links).Value = 2;
            Assert.AreEqual(3, evaluations, "after a change of the value");
            root.Reached(link - 1).Child = Chain(links - link, 3, _ => ++evaluations);
            Assert.AreEqual(5, evaluations, $"after a change of link {link}");
            Assert.AreEqual((null, 3), built.Shown);
        }
    }

    static Root RootOf(string form, Tally tally) =>
        form switch
        {
            "object" => new(() => new Fresh(tally, 1)),
            "structure" => new(() => new Boxed(tally, 1, true)),
            _ => new(() => new Boxed(tally, 1, false))
        };

    static IEnumerable<object[]> MadeAfresh =>
        from kind in new[] { single, projection, grouping }
        from form in new[] { "object", "structure" }
        from links in new[] { 1, 2, 3 }
        select new object[] { kind, form, links };

    /// <summary>
    /// A link to something made afresh at each read, which no evaluation finds where the last did, has the lambda evaluated as many times as it has links, and once more, and leaves what was read last listened to
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(MadeAfresh))]
    public void WhatIsMadeAfreshAtEachReadIsReadNoMoreThanOnceForEachLinkAndOnceMore(string kind, string form, int links)
    {
        var tally = new Tally();
        var root = RootOf(form, tally);
        using (var built = Build(kind, ThroughSteps(links), root))
        {
            Assert.AreEqual((links + 1, tally.LastMade), (tally.Evaluations, tally.Followed), "as built");
            for (var value = 2; value < 5; ++value)
            {
                tally.Evaluations = 0;
                tally.Value = value;
                root.Announce(nameof(Root.Child));
                Assert.AreEqual((null, value), built.Shown);
                Assert.AreEqual((links + 1, tally.LastMade), (tally.Evaluations, tally.Followed), $"after a change to {value}");
            }
        }
        Assert.AreEqual("", tally.Followed, "a handler was left behind");
    }

    /// <summary>
    /// A link to a structure boxed afresh at each read and equal to the last is the link it was, for which nothing is evaluated again and no handler added
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AnEqualStructureBoxedAfreshIsNoOtherLink(int links)
    {
        var tally = new Tally();
        var root = RootOf("equal structure", tally);
        using (var built = Build(single, ThroughSteps(links), root))
        {
            Assert.AreEqual((2, links), (tally.Evaluations, tally.Adds), "as built");
            tally.Value = 2;
            root.Announce(nameof(Root.Child));
            Assert.AreEqual((null, 2), built.Shown);
            Assert.AreEqual((3, links), (tally.Evaluations, tally.Adds), "after a change");
        }
        Assert.AreEqual("", tally.Followed, "a handler was left behind");
    }

    static IEnumerable<object[]> NeverSettling =>
        from form in new[] { "object", "structure", "equal structure" }
        from links in new[] { 1, 2, 3 }
        select new object[] { form, links };

    /// <summary>
    /// Something which announces, each time it is read, a change of something else the lambda reads ends in the fault which says so, whatever is made afresh beside it, and is followed again once it no longer does
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(NeverSettling))]
    public void AGetterWhichAnnouncesAChangeAtEachReadIsReadSoOftenAndNoMore(string form, int links)
    {
        var tally = new Tally();
        var root = RootOf(form, tally);
        using (var built = Build(single, ThroughSteps(links), root))
        {
            tally.Evaluations = 0;
            tally.Reading = () => ++root.Count;
            root.Announce(nameof(Root.Child));
            StringAssert.Contains(built.Shown.Fault?.Message, "never settled");
            Assert.AreEqual(form is "equal structure" ? 8 : 8 * (links + 1), tally.Evaluations);
            tally.Reading = null;
            tally.Value = 5;
            root.Announce(nameof(Root.Child));
            Assert.AreEqual((null, 5), built.Shown);
        }
        Assert.AreEqual("", tally.Followed, "a handler was left behind");
    }

    /// <summary>
    /// An object whose holder is given another each time it is read ends in the fault which says so, and is followed again once it is not
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AnObjectReplacedEachTimeItIsReadIsReadSoOftenAndNoMore(int links)
    {
        var evaluations = 0;
        var replaces = false;
        Node root = null!;
        void reading(Node _)
        {
            ++evaluations;
            if (replaces)
                root.Reached(links - 1).Child = new Node(10) { Reading = reading };
        }
        root = Chain(links, 1, reading);
        using var built = Build(single, Through(links), root);
        evaluations = 0;
        replaces = true;
        root.Child = Chain(links - 1, 2, reading);
        StringAssert.Contains(built.Shown.Fault?.Message, "never settled");
        Assert.AreEqual(8 * (links + 1), evaluations);
        replaces = false;
        root.Child = Chain(links - 1, 3, reading);
        AssertFollows(built, root, links, 3, "once it is no longer replaced");
    }

    /// <summary>
    /// What the equality of a structure throws as it is asked after the last evaluation there is to be is the fault held, which the value of that evaluation does not take the place of
    /// </summary>
    [TestMethod]
    [DataRow(single)]
    [DataRow(grouping)]
    public void WhatAnEqualityThrowsAfterTheLastEvaluationIsHeldAsTheFault(string kind)
    {
        for (var links = 1; links <= 3; ++links)
        {
            var tally = new Tally();
            var root = RootOf("structure", tally);
            using (var built = Build(kind, ThroughSteps(links), root))
            {
                tally.Evaluations = 0;
                var last = links + 1;
                tally.Reading = () => tally.EqualityThrows = tally.Evaluations == last;
                root.Announce(nameof(Root.Child));
                tally.Reading = null;
                Assert.AreEqual(last, tally.Evaluations);
                var fault = built.Shown.Fault;
                Assert.AreEqual("the equality throws", (fault as EvaluationFaultException)?.InnerException?.Message ?? fault?.Message);
                tally.EqualityThrows = false;
            }
            Assert.AreEqual("", tally.Followed, "a handler was left behind");
        }
    }

    /// <summary>
    /// An observation let go of by what it reads is not evaluated again for the links that evaluation moved, and keeps no handler
    /// </summary>
    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 1)]
    [DataRow(3, 2)]
    [DataRow(3, 3)]
    public void AnObservationLetGoOfAsItIsEvaluatedIsNotEvaluatedAgainForItsLinks(int links, int read)
    {
        var evaluations = 0;
        var nodes = new List<Node>();
        Node root = null!;
        Built? built = null;
        void reading(Node _)
        {
            ++evaluations;
            if (built is null)
                return;
            if (evaluations == read)
                built.Dispose();
            if (evaluations < links)
            {
                var replacement = Chain(links - evaluations - 1, 10, reading);
                root.Reached(evaluations).Child = replacement;
                nodes.AddRange(Enumerable.Range(0, links - evaluations).Select(replacement.Reached));
            }
        }
        root = Chain(links, 1, reading);
        nodes.AddRange(Enumerable.Range(0, links + 1).Select(root.Reached));
        built = Build(single, Through(links), root);
        evaluations = 0;
        var given = Chain(links - 1, 2, reading);
        nodes.AddRange(Enumerable.Range(0, links).Select(given.Reached));
        root.Child = given;
        Assert.AreEqual(read, evaluations);
        Assert.AreEqual(0, nodes.Sum(node => node.Handlers), "a handler was left behind");
    }

    /// <summary>
    /// A value the lambda makes, which the observation is to dispose of, is made once and disposed of once, however many evaluations a link takes
    /// </summary>
    [TestMethod]
    public void AValueMadeBesideALinkIsMadeOnceAndDisposedOfOnce()
    {
        var evaluations = 0;
        Node root = null!;
        void reading(Node read)
        {
            if (++evaluations == 1)
                root.Reached(1).Child = new Node(10) { Reading = reading };
            else if (evaluations == 2)
                read.Value = 20;
        }
        root = Chain(2, 1, reading);
        using (var built = Build(single, node => new Kept(node).Nothing + node.Child!.Child!.Value, root))
        {
            Assert.AreEqual((null, 20), built.Shown);
            Assert.AreEqual(3, evaluations);
            Assert.AreEqual((1, 0), (root.Made, root.Disposed));
            evaluations = 0;
            root.Child = Chain(1, 2, reading);
            Assert.AreEqual((null, 20), built.Shown);
            Assert.AreEqual(3, evaluations);
            Assert.AreEqual((1, 0), (root.Made, root.Disposed));
        }
        Assert.AreEqual((1, 1), (root.Made, root.Disposed));
    }
}
