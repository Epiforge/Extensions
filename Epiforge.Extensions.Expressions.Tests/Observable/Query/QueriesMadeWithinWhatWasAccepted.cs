namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// A query the consumer's own code makes as the library calls it, in a change, a read, a disposal or work the library hands on, is not refused for want of stack, since what called it was accepted already and refusing it would leave a fault where a value belongs, whereas one made by nobody but the thread itself is refused there
/// </summary>
[TestClass]
public class QueriesMadeWithinWhatWasAccepted
{
    sealed class Element(int value) :
        INotifyPropertyChanged
    {
        PropertyChangedEventHandler? handlers;
        int value = value;

        public Action? Compared { get; set; }

        public Action? Left { get; set; }

        public Action? Read { get; set; }

        public int Value
        {
            get
            {
                Read?.Invoke();
                return value;
            }
            set
            {
                this.value = value;
                handlers?.Invoke(this, new(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add => handlers += value;
            remove
            {
                handlers -= value;
                Left?.Invoke();
            }
        }

        public override bool Equals(object? obj)
        {
            Compared?.Invoke();
            return ReferenceEquals(this, obj);
        }

        public override int GetHashCode() =>
            RuntimeHelpers.GetHashCode(this);
    }

    sealed class Queued :
        SynchronizationContext
    {
        readonly Queue<(SendOrPostCallback Callback, object? State)> posted = new();

        public override void Post(SendOrPostCallback d, object? state) =>
            posted.Enqueue((d, state));

        public void Run()
        {
            while (posted.TryDequeue(out var each))
                each.Callback(each.State);
        }

        public override void Send(SendOrPostCallback d, object? state) =>
            d(state);
    }

    sealed class Made(Action disposed) :
        IDisposable
    {
        public void Dispose() =>
            disposed();
    }

    const int starved = 192 * 1_024;

    static readonly string[] ways = ["accelerated", "directly", "on the graph"];

    static readonly SortedDictionary<string, Func<CollectionObserver, Action, Action>> places = new(StringComparer.Ordinal)
    {
        ["a comparison as a query is read"] = static (collections, make) =>
        {
            var elements = new ObservableCollection<Element>([new(1), new(2)]);
            var query = collections.ObserveReadOnlyList(elements).ObserveWhere(element => element.Value > 0);
            var sought = new Element(3);
            elements[0].Compared = elements[1].Compared = sought.Compared = make;
            return () => query.Contains(sought);
        },
        ["a handler of a query being disposed of"] = static (collections, make) =>
        {
            var query = collections.ObserveReadOnlyList(new ObservableCollection<Element>([new(1)])).ObserveSelect(element => element.Value);
            query.Disposing += (_, _) => make();
            return query.Dispose;
        },
        ["a handler of an observation being disposed of"] = static (collections, make) =>
        {
            var observation = collections.ExpressionObserver.Observe<Element, int>(element => element.Value, new Element(1));
            observation.Disposing += (_, _) => make();
            return observation.Dispose;
        },
        ["a handler of a query of a list which grows"] = static (collections, make) =>
        {
            var elements = new ObservableCollection<Element>([new(1)]);
            collections.ObserveReadOnlyList(elements).CollectionChanged += (_, _) => make();
            return () => elements.Add(new(2));
        },
        ["a handler of a query of a sequence which grows"] = static (collections, make) =>
        {
            var elements = new ObservableCollection<Element>([new(1)]);
            collections.ObserveEnumerable(elements).CollectionChanged += (_, _) => make();
            return () => elements.Add(new(2));
        },
        ["a handler of a query of a dictionary which grows"] = static (collections, make) =>
        {
            var elements = new ObservableDictionary<int, int>();
            ((INotifyDictionaryChanged<int, int>)collections.ObserveReadOnlyDictionary(elements)).DictionaryChanged += (_, _) => make();
            return () => elements.Add(1, 1);
        },
        ["a handler of a query of an element which changes"] = static (collections, make) =>
        {
            var element = new Element(1);
            collections.ObserveReadOnlyList(new ObservableCollection<Element>([element])).ObserveSelect(element => element.Value).CollectionChanged += (_, _) => make();
            return () => element.Value = 2;
        },
        ["a handler of an observation of an element which changes"] = static (collections, make) =>
        {
            var element = new Element(1);
            collections.ExpressionObserver.Observe<Element, int>(element => element.Value, element).PropertyChanged += (_, _) => make();
            return () => element.Value = 2;
        },
        ["an observation of a constant which changes"] = static (collections, make) =>
        {
            var constant = new ObservableCollection<int>([1]);
            collections.ExpressionObserver.Observe(() => constant.Count + constant[0]).PropertyChanged += (_, _) => make();
            return () => constant[0] = 2;
        },
        ["a getter read as an element arrives"] = static (collections, make) =>
        {
            var elements = new ObservableCollection<Element>([new(1)]);
            collections.ObserveReadOnlyList(elements).ObserveSelect(element => element.Value);
            return () => elements.Add(new(2) { Read = make });
        },
        ["an accessor called as a condition is given up"] = static (collections, make) =>
        {
            var element = new Element(1) { Left = make };
            var cancellation = new CancellationTokenSource();
            collections.ExpressionObserver.ConditionAsync(() => element.Value > 9, cancellation.Token);
            return cancellation.Cancel;
        },
        ["an accessor called as an element leaves"] = static (collections, make) =>
        {
            var elements = new ObservableCollection<Element>([new(1) { Left = make }]);
            collections.ObserveReadOnlyList(elements).ObserveSelect(element => element.Value);
            return () => elements.RemoveAt(0);
        },
        ["a handler of a query a context is told of later"] = static (collections, make) =>
        {
            var context = new Queued();
            var elements = new ObservableCollection<Element>([new(1)]);
            collections.ObserveReadOnlyList(elements).ObserveSelect(element => element.Value).ObserveUsingSynchronizationContextEventually(context).CollectionChanged += (_, _) => make();
            elements.Add(new(2));
            return context.Run;
        },
        ["a value disposed of as the query which made it is"] = static (collections, make) =>
        {
            var query = collections.ObserveReadOnlyList(new ObservableCollection<Element>([new(1)])).ObserveSelect(element => new Made(make));
            return query.Dispose;
        }
    };

    static IEnumerable<object[]> Rows =>
        from place in places.Keys
        from way in ways
        select new object[] { place, way };

    static Expression<Func<Element, int>> Sum(int additions)
    {
        var parameter = Expression.Parameter(typeof(Element));
        var read = Expression.Property(parameter, nameof(Element.Value));
        Expression body = read;
        for (var i = 0; i < additions; ++i)
            body = Expression.Add(body, read);
        return Expression.Lambda<Func<Element, int>>(body, parameter);
    }

    static Exception? OnAThread(int stack, Action act)
    {
        Exception? thrown = null;
        var thread = new Thread(() =>
        {
            try
            {
                act();
            }
            catch (Exception ex)
            {
                thrown = ex;
            }
        }, stack);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(1)), "the thread never ended");
        return thrown;
    }

    /// <summary>
    /// Yields how many additions a lambda needs before a thread with a very small stack is refused it, which the size of the runtime's own frames decides, or <c>null</c> where it is refused none
    /// </summary>
    static int? RefusedAt(Action<int> make)
    {
        for (var additions = 30; additions <= 2_010; additions += 20)
            if (OnAThread(starved, () => make(additions)) is { } thrown)
                return thrown is InsufficientExecutionStackException ? additions : throw thrown;
        return null;
    }

    [TestMethod]
    [DynamicData(nameof(Rows))]
    public void AQueryMadeThereIsNotRefused(string place, string way)
    {
        var options = new ExpressionObserverOptions
        {
            ObservesElementsDirectly = way == "directly",
            UseObservationAcceleration = way != "on the graph"
        };
        options.AddConstructedTypeDisposal(typeof(Made));
        var observer = new ExpressionObserver(options);
        var collections = new CollectionObserver(observer);
        var reported = new ConcurrentQueue<Exception>();
        collections.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        };
        observer.UnhandledException += (_, e) =>
        {
            reported.Enqueue(e.Exception);
            e.Handled = true;
        };
        int make(int additions)
        {
            using var elements = collections.ObserveReadOnlyList(new ObservableCollection<Element>([new(2)]));
            using var query = elements.ObserveSelect(Sum(additions));
            return query[0];
        }
        var refused = RefusedAt(additions => make(additions));
        Assert.IsNotNull(refused, "the thread itself was refused nothing, so the row tries nothing");
        var isMaking = false;
        var became = new ConcurrentQueue<string>();
        var act = places[place](collections, () =>
        {
            if (!isMaking)
                return;
            isMaking = false;
            try
            {
                became.Enqueue($"{make(refused.Value)}");
            }
            catch (Exception ex)
            {
                became.Enqueue(ex.GetType().Name);
            }
        });
        isMaking = true;
        Assert.IsNull(OnAThread(starved, act));
        Assert.AreEqual($"{2 * (refused + 1)}", string.Join(", ", became));
        Assert.AreEqual(0, reported.Count, string.Join(Environment.NewLine, reported));
    }

    static Expression Lambda(Type type, int additions)
    {
        var parameters = type.GetMethod("Invoke")!.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType)).ToArray();
        var returned = type.GetMethod("Invoke")!.ReturnType;
        var read = parameters.LastOrDefault(parameter => parameter.Type == typeof(Element)) is { } element ? Expression.Property(element, nameof(Element.Value)) : parameters.Length > 0 ? parameters[0] : (Expression)Expression.Property(Expression.Constant(new Element(2)), nameof(Element.Value));
        var body = read;
        for (var i = 0; i < additions; ++i)
            body = Expression.Add(body, read);
        body = returned == typeof(bool) ? Expression.GreaterThan(body, Expression.Constant(0)) : returned == typeof(IEnumerable<int>) ? Expression.NewArrayInit(typeof(int), body) : returned == typeof(IComparable) ? Expression.Convert(body, returned) : body;
        return Expression.Lambda(type, body, parameters);
    }

    static object? Argument(Type type, bool isObserved, int additions) =>
        type == typeof(LambdaExpression) ? Lambda(typeof(Func<Element, int>), additions) :
        type.IsSubclassOf(typeof(LambdaExpression)) ? Lambda(type.GetGenericArguments()[0], additions) :
        type == typeof(IComparer<int>) ? Comparer<int>.Default :
        type == typeof(IEqualityComparer<int>) ? EqualityComparer<int>.Default :
        type == typeof(object[]) ? new object[] { new Element(2) } :
        type == typeof(Element) && isObserved ? new Element(2) :
        type.IsValueType ? Activator.CreateInstance(type) : null;

    static readonly (string Name, Type Type)[] made =
    [
        ("an observer", typeof(IExpressionObserver)),
        ("a query of a collection", typeof(IObservableCollectionQuery<Element>)),
        ("a query of a dictionary", typeof(IObservableDictionaryQuery<int, Element>))
    ];

    static MethodInfo[] MembersTakingLambdas(Type type) =>
        [.. type.GetMethods()
            .Where(method => method.Name != nameof(IExpressionObserver.IsExpressionValueDisposed) && method.GetParameters().Any(parameter => typeof(LambdaExpression).IsAssignableFrom(parameter.ParameterType)))
            .Select(method => method.IsGenericMethodDefinition ? method.MakeGenericMethod([.. method.GetGenericArguments().Select((argument, i) => type == typeof(IExpressionObserver) && i < method.GetGenericArguments().Length - 1 ? typeof(Element) : typeof(int))]) : method)
            .OrderBy(method => method.ToString(), StringComparer.Ordinal)];

    /// <remarks>
    /// Orderings and ranks are left out, since what refuses them can be reached first as they observe their keys, which reports the refusal rather than throwing it, depending on how the runtime compiled what leads there
    /// </remarks>
    static IEnumerable<object[]> MemberRows =>
        from each in made
        from i in Enumerable.Range(0, MembersTakingLambdas(each.Type).Length)
        where MembersTakingLambdas(each.Type)[i].Name is not ("ObserveOrderBy" or "ObserveRank")
        select new object[] { each.Name, i, MembersTakingLambdas(each.Type)[i].Name };

    /// <summary>
    /// Every member of an observer and of a query of a collection or a dictionary which takes a lambda refuses one its thread has too little stack for with an exception, rather than overflowing the stack, and takes it on a thread which has enough
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(MemberRows))]
    public void AMemberTakingALambdaRefusesOneItsThreadHasNoStackFor(string of, int member, string name)
    {
        var type = made.Single(each => each.Name == of).Type;
        var method = MembersTakingLambdas(type)[member];
        Assert.AreEqual(name, method.Name);
        var collections = new CollectionObserver(new ExpressionObserver());
        using var elements = collections.ObserveReadOnlyList(new ObservableCollection<Element>([new(2)]));
        using var pairs = collections.ObserveReadOnlyDictionary(new ObservableDictionary<int, Element> { [1] = new(2) });
        object target = of switch
        {
            "an observer" => collections.ExpressionObserver,
            "a query of a collection" => elements,
            _ => pairs
        };
        void make(int additions)
        {
            var result = method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, [.. method.GetParameters().Select(parameter => Argument(parameter.ParameterType, of == "an observer", additions))], null);
            if (result is Task { IsFaulted: true } task)
                task.GetAwaiter().GetResult();
            (result as IDisposable)?.Dispose();
        }
        var refused = RefusedAt(make);
        Assert.IsNotNull(refused, "nothing was refused");
        Assert.IsNull(OnAThread(16 * 1_024 * 1_024, () => make(refused.Value)));
    }
}
