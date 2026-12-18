namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

using Part = MadeValuesHeldByBusyQueries.Part;
using World = MadeValuesHeldByBusyQueries.World;

/// <summary>
/// A query which shows what others hold keeps nothing of it, and has what reads it read it again only where that has been shown a change before being told of it
/// </summary>
[TestClass]
[DoNotParallelize]
public class ViewsKeepNothing
{
    static readonly Dictionary<string, Func<IObservableCollectionQuery<int>, IObservableCollectionQuery<int>, IObservableCollectionQuery<int>>> views = new()
    {
        ["append"] = (first, _) => first.ObserveAppend(-1),
        ["concat"] = (first, second) => first.ObserveConcat(second),
        ["five concats"] = (first, second) => Nested(first, second, first, second, first, second),
        ["prepend"] = (first, _) => first.ObservePrepend(-1),
        ["slice"] = (first, _) => first.ObserveSkip(1)
    };

    static IObservableCollectionQuery<int> Nested(params IObservableCollectionQuery<int>[] operands)
    {
        var nested = operands[0];
        for (var i = 1; i < operands.Length; ++i)
            nested = nested.ObserveConcat(operands[i]);
        return nested;
    }

    static CollectionObserver Observer() =>
        ElementObservation.Observer(true);

    static string Show(IEnumerable<int> items) =>
        string.Join(",", items);

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Read(IObservableCollectionQuery<int> view, int length)
    {
        foreach (var _ in view)
            break;
        _ = view[length - 2];
    }

    static readonly ConcurrentDictionary<Type, FieldInfo[]> fieldsOfTypes = new();

    static FieldInfo[] FieldsOf(Type type) =>
        fieldsOfTypes.GetOrAdd(type, static type =>
        {
            var fields = new List<FieldInfo>();
            for (var declaring = type; declaring is not null; declaring = declaring.BaseType)
                fields.AddRange(declaring.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public));
            return [.. fields.Where(field => !field.FieldType.IsPointer && !field.FieldType.IsByRefLike)];
        });

    /// <summary>
    /// Adds everything the objects specified reach, themselves or through others, other than weakly or through the runtime's own descriptions of types, to what is reached already, yielding how many objects, fields and places in arrays were added
    /// </summary>
    static long Reach(HashSet<object> reached, params object[] from)
    {
        var added = 0L;
        var following = new Stack<object>(from);
        while (following.TryPop(out var each))
        {
            if (each is Assembly or MemberInfo or Module or Thread or WeakReference or string || each.GetType() is { IsPrimitive: true } or { IsEnum: true })
                continue;
            if (!each.GetType().IsValueType)
            {
                if (!reached.Add(each))
                    continue;
                ++added;
            }
            if (each is Array array)
            {
                added += array.LongLength;
                if (array.GetType().GetElementType() is { IsPrimitive: true } or { IsPointer: true })
                    continue;
                foreach (var item in array)
                    if (item is not null)
                        following.Push(item);
                continue;
            }
            foreach (var field in FieldsOf(each.GetType()))
            {
                ++added;
                if (field.GetValue(each) is { } value)
                    following.Push(value);
            }
        }
        return added;
    }

    /// <summary>
    /// Counts what a view keeps, itself or by way of what it reads, which is what is reached once it is built, changed and read and was not before, whatever else the process holds
    /// </summary>
    static long Kept(string view, int length)
    {
        var source = new ObservableRangeCollection<int>(Enumerable.Range(0, length));
        var list = Observer().ObserveReadOnlyList(source);
        var other = list.CollectionObserver.ObserveReadOnlyList(new ObservableRangeCollection<int>([1, 2]));
        var reached = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Assert.IsTrue(Reach(reached, source, list, other) > length, "what the view reads was not reached");
        var built = views[view](list, other);
        source.RemoveAt(1);
        source.Insert(1, 7);
        Read(built, length);
        return Reach(reached, source, list, other, built);
    }

    public static IEnumerable<object[]> Views =>
        views.Keys.Select(view => new object[] { view });

    /// <summary>
    /// What a view keeps is as much whatever the length of what it shows, once built, changed and read
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Views))]
    public void AViewKeepsAsMuchWhateverItsLength(string view)
    {
        Kept(view, 10);
        var (few, many) = (Kept(view, 10), Kept(view, 50000));
        Assert.IsTrue(few > 0, "the view was not reached");
        Assert.AreEqual(few, many, $"keeps {few} objects, fields and places in arrays over 10 elements and {many} over 50,000");
    }

    /// <summary>
    /// A scalar query of a position, built as an operand has changed and the concatenation over it has yet to hear, finds what the concatenation shows there
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void APositionReadBeforeAChangeIsHeardIsWhatIsShownThere(bool adds)
    {
        var observer = Observer();
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        using var list = observer.ObserveReadOnlyList(contents);
        using var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([7, 8]));
        IObservableCollectionQuery<int>? concatenated = null;
        var found = new List<string>();
        using var earlier = list.ObserveWhere(item => item > 0);
        ((INotifyCollectionChanged)earlier).CollectionChanged += (_, _) =>
        {
            if (concatenated is null)
                return;
            using var last = concatenated.ObserveLast();
            using var second = concatenated.ObserveElementAt(1);
            using var chosen = concatenated.ObserveElementAt(count => count - 1);
            found.Add($"{concatenated.Last()} {last.Evaluation.Result} {chosen.Evaluation.Result}, {concatenated.ElementAt(1)} {second.Evaluation.Result}, {last.Evaluation.Fault ?? second.Evaluation.Fault ?? chosen.Evaluation.Fault}");
        };
        concatenated = list.ObserveConcat(other);
        if (adds)
            contents.Add(4);
        else
            contents.RemoveAt(0);
        Assert.AreEqual(adds ? "8 8 8, 2 2, " : "8 8 8, 3 3, ", string.Join("|", found));
    }

    static void Seam(string name, Action<object>? action) =>
        typeof(CollectionObserver).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.Query.ObservableQuerySeams", true)!.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, action);

    static Thread Begun(Action action)
    {
        var thread = new Thread(() => action()) { IsBackground = true };
        thread.Start();
        return thread;
    }

    /// <summary>
    /// Another thread takes a concatenation up as it has taken a change and is about to number its own, which that thread either finds done or not begun
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AConcatenationReadAsItTakesAChangeIsReadWithAllOfItOrNone(bool isFirst)
    {
        var observer = Observer();
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        var list = observer.ObserveReadOnlyList(contents);
        var other = observer.ObserveReadOnlyList(new ObservableRangeCollection<int>([7, 8]));
        var concatenated = isFirst ? list.ObserveConcat(other) : other.ObserveConcat(list);
        IObservableCollectionQuery<int>? taken = null;
        Thread? taking = null;
        Seam("Numbering", _ =>
        {
            if (taking is not null)
                return;
            taking = Begun(() => taken = Observer().ObserveReadOnlyList(concatenated));
            taking.Join(200);
        });
        try
        {
            contents.Insert(1, 9);
        }
        finally
        {
            Seam("Numbering", null);
        }
        Assert.IsTrue(taking!.Join(20000));
        Assert.AreEqual(Show(concatenated), Show(taken!));
        contents.Add(4);
        Assert.AreEqual(Show(concatenated), Show(taken!));
    }

    /// <summary>
    /// Another thread changes the second operand of a concatenation as a slice of it plans what to announce of a change of the first, so that what it reads to plan by is not what the change left; whoever follows the slice by what it announces holds what it does
    /// </summary>
    [TestMethod]
    public void ASliceWhoseSourceChangesAsItPlansAnnouncesWhatItComesToShow()
    {
        var observer = Observer();
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        var others = new ObservableRangeCollection<int>([7, 8, 9]);
        var sliced = observer.ObserveReadOnlyList(contents).ObserveConcat(observer.ObserveReadOnlyList(others)).ObserveTake(4);
        var mirror = sliced.ToList();
        var wrong = new List<string>();
        ((INotifyCollectionChanged)sliced).CollectionChanged += (_, e) =>
        {
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                mirror = [.. sliced];
                return;
            }
            for (var i = 0; i < (e.OldItems?.Count ?? 0); ++i)
            {
                if (mirror[e.OldStartingIndex] != (int)e.OldItems![i]!)
                    wrong.Add($"{e.Action} says {e.OldItems[i]} where {mirror[e.OldStartingIndex]} was");
                mirror.RemoveAt(e.OldStartingIndex);
            }
            for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                mirror.Insert(e.NewStartingIndex + i, (int)e.NewItems![i]!);
        };
        Thread? changing = null;
        Seam("Planning", _ =>
        {
            if (changing is not null)
                return;
            changing = Begun(() => others.Insert(0, 5));
            changing.Join(200);
        });
        try
        {
            contents.Insert(0, 0);
        }
        finally
        {
            Seam("Planning", null);
        }
        Assert.IsTrue(changing!.Join(20000));
        Assert.AreEqual("", string.Join("; ", wrong));
        Assert.AreEqual("0,1,2,3", Show(sliced));
        Assert.AreEqual(Show(sliced), Show(mirror));
    }

    sealed class Enumerated(Action enumerating) :
        IEnumerable<int>
    {
        public IEnumerator<int> GetEnumerator()
        {
            enumerating();
            yield return 5;
        }

        IEnumerator IEnumerable.GetEnumerator() =>
            GetEnumerator();
    }

    /// <summary>
    /// Another thread changes the second operand of a concatenation as a query is built over it, between the operands being read, and the concatenation hears of it only once the query has been built
    /// </summary>
    [TestMethod]
    public void AnOperandWhichChangesAsTheOtherIsReadIsTakenToHaveBeenShown()
    {
        var observer = Observer();
        var contents = new ObservableRangeCollection<int>([1, 2, 3]);
        var list = observer.ObserveReadOnlyList(contents);
        using var told = new ManualResetEventSlim();
        using var built = new ManualResetEventSlim();
        var earlier = list.ObserveWhere(item => item > 0);
        ((INotifyCollectionChanged)earlier).CollectionChanged += (_, _) =>
        {
            told.Set();
            built.Wait(20000);
        };
        Thread? changing = null;
        var isBuilt = false;
        var first = observer.ObserveReadOnlyList(new[]
        {
            new Enumerated(() =>
            {
                if (!isBuilt || changing is not null)
                    return;
                changing = Begun(() => contents.Insert(1, 9));
                Assert.IsTrue(told.Wait(20000));
            })
        }).ObserveSelectMany(items => items);
        isBuilt = true;
        var concatenated = first.ObserveConcat(list);
        var over = concatenated.ObserveWhere(item => item > 0);
        built.Set();
        Assert.IsTrue(changing!.Join(20000));
        Assert.AreEqual("5,1,9,2,3", Show(concatenated));
        Assert.AreEqual("5,1,9,2,3", Show(over));
    }

    public static IEnumerable<object[]> Readers =>
        from reads in new[] { "nothing", "by index", "by enumeration", "the count" } from place in new[] { "the outermost", "an inner one", "an operand", "a query made before them" } select new object[] { reads, place };

    /// <summary>
    /// Counts what the outermost of five nested concatenations announces as resets over two hundred changes of one element or of a membership, as a handler reads the outermost, which has heard of the change by the time any handler of it, of an inner one or of an operand is told, though not by the time one of a query made over an operand before it is
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Readers))]
    public void AReadWithinAChangeHasNothingReadAgainUnlessItWasAheadOfIt(string reads, string place)
    {
        var world = new World();
        var observer = Observer();
        var parts = Enumerable.Range(0, 6).Select(list => new ObservableRangeCollection<Part>(Enumerable.Range(0, 20).Select(i => new Part(world, $"{list}.{i}", i)))).ToArray();
        var operands = parts.Select(list => observer.ObserveReadOnlyList(list).ObserveSelect(part => part.Size).ObserveWhere(size => size > 3).ObserveOrderBy(size => size)).ToArray();
        var earlier = operands[1].ObserveWhere(size => size >= 0);
        var inner = Nested(operands[0], operands[1], operands[2]);
        var outermost = Nested(inner, operands[3], operands[4], operands[5]);
        var mirror = outermost.ToList();
        var (announced, resets) = (0, 0);
        ((INotifyCollectionChanged)outermost).CollectionChanged += (_, e) =>
        {
            ++announced;
            if (e.Action is NotifyCollectionChangedAction.Reset)
            {
                ++resets;
                mirror = [.. outermost];
                return;
            }
            for (var i = 0; i < (e.OldItems?.Count ?? 0); ++i)
                mirror.RemoveAt(e.OldStartingIndex);
            for (var i = 0; i < (e.NewItems?.Count ?? 0); ++i)
                mirror.Insert(e.NewStartingIndex + i, (int)e.NewItems![i]!);
        };
        var read = 0;
        ((INotifyCollectionChanged)(place switch { "the outermost" => outermost, "an inner one" => inner, "an operand" => operands[1], _ => earlier })).CollectionChanged += (_, _) =>
        {
            ++read;
            if (reads == "by index")
                _ = outermost[0] + outermost[^1];
            else if (reads == "by enumeration")
                _ = outermost.Sum();
            else if (reads == "the count")
                _ = outermost.Count;
        };
        var random = new Random(1);
        for (var change = 0; change < 200; ++change)
        {
            parts[change % 6][random.Next(20)].Size = random.Next(10);
            Assert.AreEqual(Show(operands.SelectMany(operand => operand)), Show(outermost));
            Assert.AreEqual(Show(outermost), Show(mirror));
        }
        Assert.IsTrue(read > 0);
        Assert.AreEqual(place == "a query made before them" && reads.StartsWith("by", StringComparison.Ordinal) ? read : 0, resets, $"of {announced} announced, {read} read");
    }

    /// <summary>
    /// What a handler or a lambda over a concatenation throws, and the disposal of what is over it, leave it and everything else over it right
    /// </summary>
    [TestMethod]
    [DataRow("handler")]
    [DataRow("lambda")]
    [DataRow("disposal")]
    [DataRow("interrupt")]
    public void WhatGoesWrongOverAConcatenationLeavesItRight(string what)
    {
        var world = new World();
        var observer = Observer();
        observer.UnhandledException += (_, e) => e.Handled = true;
        ((ExpressionObserver)observer.ExpressionObserver).UnhandledException += (_, e) => e.Handled = true;
        var parts = new ObservableRangeCollection<Part>(Enumerable.Range(1, 4).Select(i => new Part(world, $"{i}", i)));
        var others = new ObservableRangeCollection<Part>(Enumerable.Range(5, 4).Select(i => new Part(world, $"{i}", i)));
        var concatenated = observer.ObserveReadOnlyList(parts).ObserveConcat(observer.ObserveReadOnlyList(others)).ObserveAppend(new Part(world, "last", 9));
        var armed = false;
        var query = concatenated.ObserveSelect(part => part.Size);
        var beside = concatenated.ObserveWhere(part => part.Size > 2).ObserveSelect(part => part.Size);
        if (what == "handler")
            ((INotifyCollectionChanged)concatenated).CollectionChanged += (_, _) => throw new InvalidOperationException();
        else if (what == "disposal")
            ((INotifyCollectionChanged)concatenated).CollectionChanged += (_, _) => query.Dispose();
        foreach (var part in parts.Concat(others))
            part.Reading = () =>
            {
                if (!armed)
                    return;
                armed = false;
                if (what == "lambda")
                    throw new InvalidOperationException();
                if (what == "interrupt")
                {
                    Thread.CurrentThread.Interrupt();
                    Thread.Sleep(Timeout.Infinite);
                }
            };
        var next = 10;
        for (var step = 0; step < 12; ++step)
        {
            armed = what is "lambda" or "interrupt";
            var changed = step % 2 == 0 ? parts : others;
            var thread = new Thread(() =>
            {
                try
                {
                    if (step % 3 == 0)
                        changed.Insert(1, new Part(world, $"{next}", next++));
                    else if (step % 3 == 1)
                        changed.RemoveAt(0);
                    else
                        changed[0].Size = next++;
                }
                catch (ThreadInterruptedException)
                {
                }
            }) { IsBackground = true };
            thread.Start();
            Assert.IsTrue(thread.Join(20000));
            armed = false;
            changed[^1].Size = changed[^1].Size;
            var expected = parts.Concat(others).Select(part => part.Size).Append(9).ToArray();
            Assert.AreEqual(Show(expected), Show(concatenated.Select(part => part.Size)), $"after {step}");
            Assert.AreEqual(Show(expected.Where(size => size > 2)), Show(beside), $"after {step}");
            if (what != "disposal" && what != "lambda")
                Assert.AreEqual(Show(expected), Show(query), $"after {step}");
        }
    }
}
