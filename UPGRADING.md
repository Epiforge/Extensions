# Upgrading From 8.0.0
This goes from 8.0.0 of Epiforge.Extensions.Expressions to 10.0.0, with the versions of the other packages which come with it. The release notes of each package say what else changed.

## Should You Upgrade?
The observers and queries of 10.0.0 were written anew. They do most of what those of 8.0.0 did, under the same names, and give the answers LINQ would give in many places where 8.0.0 didn't. They no longer do everything, though, so look through this page first.

Stay on 8.0.0, or change your app before you upgrade, if:
- several threads change your objects at once, or one builds or reads a query while another changes what it's made from, and you can't put a lock around that or hand the changes to one thread. 10.0.0 doesn't allow it, and doesn't tell you when it happens.
- you use `ObserveConcurrently`, which has nothing in its place.

Some things cost more than in 8.0.0. Measured on one PC with .NET 10, over 10 and over 1,000 elements:
- a change which moves an element to another group takes 2.0 to 2.2 times as long, 419 to 604 ns instead of 210 to 277.
- a change of a property which no lambda reads takes 2.5 to 2.9 times as long, 38 to 47 ns instead of 14 to 19.
- a change of a property which a lambda reads, but which leaves the result as it was, takes 1.8 to 2.3 times as long under a filter, a projection or a grouping, and 1.8 to 1.9 times under an ordering of a filter. Under an ordering alone, it takes 0.82 to 1.14 times as long.
- a change which alters the result of a single observed expression takes 1.5 times as long, 100 ns instead of 68.
- observing a lambda which you keep in a field, for another argument than it is observed for already, takes 3.2 times as long, 362 ns instead of 115, and allocates 2.9 times as much, 936 bytes instead of 328.
- adding an element to a grouping and removing it again takes 1.6 to 1.8 times as long, 631 to 675 ns instead of 365 to 385. Under a filter, an ordering or a projection of 10 elements it takes 1.1 to 1.2 times as long, but less time than in 8.0.0 over 1,000.
- adding an element to an ordering and removing it again allocates 1.7 times as much, 1.4 KB instead of 0.8, and under an ordering of a filter 1,504 bytes instead of 1,456. A change of a projection allocates 256 bytes instead of 216, and one of an ordering of a filter 568 instead of 445.
- a list with no queries over it holds more memory, 65 KB instead of 9 KB for 1,000 elements. So does an `ObserveSelectMany`, 1.5 times as much where each of 1,000 elements has a list of ten.

We believe that part of the time pays for letting any thread dispose of a query while another makes a change, but that wasn't measured on its own.

Other queries hold less memory. Over 1,000 elements it is 0.48 to 0.61 times as much for a filter, an ordering, a projection, a grouping or a sum, 0.80 for a dictionary, and 0.86 for an `ObserveDistinct` whose elements all differ.

Other changes are faster:
- a change which alters a filter, an ordering, a projection or an ordering of a filter takes 0.38 to 0.78 times as long, such as 92 ns instead of 142 for a filter over 1,000 elements.
- adding an element and removing it again takes 0.54 to 0.88 times as long under those over 1,000 elements.
- building a query when an equal one is there already takes 0.31 to 0.54 times as long, and allocates 0.57 to 0.86 times as much, such as 1.2 KB instead of 2.0 for a filter.
- observing a lambda written inline, where an equal one is observed already, takes 0.03 times as long, 0.9 μs instead of 30.1.

What building a query takes beside 8.0.0 when no equal one is there wasn't measured for this version.

## Three Things to Look at First
**1. Threads.** `IsThreadSafe` was on by default, and is gone. Now any number of threads may read and build queries and observations at the same time, or one thread may change what they observe, but never both. Any thread may dispose of them at any time.

8.0.0 and 9.0.0 let you build a query while another thread changed what it was made over. 10.0.0 doesn't: that may throw, such as an `IndexOutOfRangeException`, or, rarely, give wrong results from then on, which nothing tells you of. So look for every place that builds a query, and have it hold the lock which your changes hold, or keep what each thread changes apart.

If everything happens on your user interface thread, there is nothing to do. Otherwise, see "One Thread Changes, or Many Read" in the README.

**2. What your handlers throw.** In 8.0.0, an exception thrown by a handler of a query or an observation came out of the setter which made the change. Now the setter returns, the other handlers are still called, and `UnhandledException` of the observer has the exception. So does it if a `Dispose` throws, or a `DisposeAsync`, also when nobody waits for it. **If no handler of that event marks it as `Handled`, your program ends.** Subscribe to it on every `CollectionObserver` and `ExpressionObserver` you create:

```csharp
collectionObserver.UnhandledException += (sender, e) =>
{
    logger.LogError(e.Exception, "{Kind}", e.Kind);
    e.Handled = true;
};
```

**3. What gets disposed of.** What your expressions make with `new` is disposed of, as before, but can't have an initializer any more: `new Portrait(x.Path) { Width = 5 }` throws a `NotSupportedException`, so give the constructor what it needs. What a static method returns no longer is, unless the method says so with `[return: DisposeWhenDiscarded]`. Mark such methods, or what they return is never disposed of. If you can't mark one because it isn't yours, name it with `AddMethodReturnValueDisposal` on the `ExpressionObserverOptions` you make your observers with. Look for static methods in your expressions which return something disposable: without the mark, an app which relied on the old default leaks without a sound. And each call now has a `Dispose` of its own, also if a method returns the same object again. In 8.0.0, a second call for the same element which did so had none. Return something new at each call. If you hand out something shared, count each call as a use and each `Dispose` as its end.

## What Is Gone, and What to Use Instead

| Gone | Instead |
|---|---|
| Every option of `ExpressionObserverOptions` but those about disposal, `Optimizer` and `UseObservationAcceleration`, which is new | See the next rows. Those which stay are as they were, except `DisposeStaticMethodReturnValues` |
| `new CollectionObserver(expressionObserver)` with an `IExpressionObserver` of your own | It takes only an `ExpressionObserver`, whose options it copies, and throws an `ArgumentException` for any other |
| `UseDirectSubscription`, `ObservesElementsDirectly` | Nothing. The new way of observing is always on, unless you set `UseObservationAcceleration` to `false`, which gives you the graph as a model of correctness and is not for production |
| `AddIgnoredPropertyChangeNotification` | Nothing. The results are the same without it |
| `Logger`, `EventIds` | `UnhandledException`, and `OperationFault` or `Evaluation` for what your expressions throw |
| `DirectSubscriptionAnalyzer` and what belongs to it | Nothing. Whatever can't be observed throws a `NotSupportedException` as you build the query |
| `ConstantExpressionsListenForCollectionChanged` and the three like it | Nothing. A captured collection or dictionary is always followed. If you don't want that, hand over a copy |
| `IsMethodReturnValueDisposed` and the like of an observer | Ask the options you made it with |
| `CachedObservableExpressions`, `CachedObservableQueries` | `ExpressionsHeld`, `QueriesHeld`. They count what was handed out and not disposed of yet |
| `ExpressionProcessingException` | The exception which was thrown, itself |
| `Duplicate` | Nothing. An expression tree can't be changed, so the original does as well |
| `ObserveUsingSynchronizationContext`, `ObserveUsingSynchronizationCallback` | The two of the same name ending in `Eventually`. The thread which makes a change no longer waits for it to be shown. Make such a copy on the thread which changes the list |
| `ObserveUsingSyncRoot`, `ObserveUsingSyncRootEventually` | Take the lock yourself, around each change and around each read |
| `ObserveRank` | `ObserveOrderBy`, or `ObserveCount` of those which come before |
| `ObserveConcurrently` | Nothing |
| Classes of your own derived from `CollectionObserver` or `ExpressionObserver` | Both are sealed now. Hold one, and hand calls on to it |
| `IObservableDictionaryQuery<string?, T>`, and any other type of key which allows `null` | A key can't be `null`. In a generic method or class of yours, add `where TKey : notnull` |
| `IObservableScalarQuery<string>` for what `ObserveFirstOrDefault` and the others ending in `OrDefault` yield | `IObservableScalarQuery<string?>`. The compiler warns otherwise |
| `observer.ObserveList(list)` with an `IList`, as a method of the observer | It's an extension method now. Without `using Epiforge.Extensions.Expressions.Observable.Query;` the compiler says that type arguments can't be inferred |
| The name `constuctorParameterTypes`, written out as you call `AddConstructedTypeDisposal` or `RemoveConstructedTypeDisposal` | `constructorParameterTypes` |

If you implement `IExpressionObserver` or `ICollectionObserver` yourself, both are much smaller now, and have new members.

## What Behaves Differently
**Order.** Everything now stands where LINQ would put it. Elements with equal keys in an `ObserveOrderBy` stand as in the list, where they stood as they had arrived. Groupings stand in the order of their first elements, and `ObserveDistinct` shows the first of those which are equal. So moving an element can move a grouping.

**When two values count as the same.** As before, that is for their own `Equals` to say. If a new object equals the old one, nothing is told and the old one stays. What is new is that the new one is then disposed of at once, if it's to be disposed of at all. In 8.0.0 it never was. Where an equal one comes from another element, a query such as `ObserveFirst` now tells of it, unless it is a number, a text or something else which can hold nothing to be disposed of. 8.0.0 went on showing the old one, even after its `Dispose`. So expect such a query over records to tell a little more often. 9.0 did so already for classes which can be derived from. Compared to that, it's new for sealed classes and records. If your `Equals` ignores what an object was made with, as where all tabs are equal in `x => new Tab(new Child(x.A))`, the old tab stays, but its child is replaced and disposed of. Have `Equals` heed it, or have the tab make it.

**Fields and captured locals.** They were read once and kept. Now they may be read again whenever the expression is evaluated, though nothing evaluates it because they changed, and when that happens isn't promised. If you assign a captured local after you built the query, copy it first, and capture the copy. If the query is to follow it, make it a property which announces its changes. The same goes for static properties.

**How often your methods are called.** In 8.0.0, a method which an expression called with nothing of the element, as in `x => x.Rank > app.Limit()`, was called once for all elements. Now it's called for each. If it takes long, call it before you build the query, and capture what it returned. A captured property which announces its changes, as in `x => x.Rank > app.Limit`, is still read once for all elements when the query is built and whenever the property changes. Equal parts of several observations made with `Observe` were shared, and now each observation reads and calls for itself. Equal filters, orderings, casts, projections, flattenings, groupings and lookups over one query still share their work, unless their lambda reads a captured local, a field that can be assigned, a static property or an array. Projections which make something with `new` no longer do, and neither do sums and the like. An `ObserveSelectMany` still does if its lambda is one call or property which is given only the element, what that has, and constants. If a captured property announces a change and nothing worked out from it alone is different, as in `x => x.Day == DayOf(clock.Now)` for most ticks of the clock, the elements aren't read again. So don't count on such a tick to pick up what changed without announcing it, such as a captured local.

**One object for each element.** `x => new Portrait(app.DefaultPath)`, which uses nothing of `x`, made one object for all elements. Now each element gets its own.

**Collections of an element.** `x => x.Items.Any()` now follows `Items`. In 8.0.0 it didn't.

**Objects your expressions make.** As before, what is to be disposed of stays as long as its constructor is given the same, and any other object is made anew whenever the expression is evaluated again. What an expression made in a branch stays too, also while that branch isn't taken: in `x => x.IsSelected ? new Details(x) : null`, the `Details` is disposed of when `x` leaves the list or when it's replaced, not when `x` is no longer selected. If an object's state matters, make it disposable, or make it from the element alone in an expression which reads nothing else. A captured collection counts as changed when its contents change, now also for what is to be disposed of: `x => new TabView(x, items)` makes another `TabView` when an item is added, where a disposable one stayed in 8.0.0. That doesn't go for one which a method hands on, as in `x => new TabView(items.AsEnumerable())`: a disposable `TabView` stays, as in 8.0.0, where 9.0.0 made another. Give the constructor `items` itself, or `items.ToList()`. What does count is the element itself, if it's a collection, as in `group => new Total(group)`. So does a query made in the expression: `x => new TabView(x, all.ObserveTake(9))` makes another `TabView` whenever that query changes, where one stayed in 8.0.0. If a `TabView` is to stay, make the query beforehand and have `x` hold it in a property.

A method is called again whenever the expression is evaluated, so in `x => new Row(x.Name, new TabView(x, x.Items.ToList()))` a new name now makes another `TabView` too, disposable or not: give it `x.Items` itself. An object which your expression makes only to give it to a method, as in `x => Tuple.Create(x.Name, new TabView(x))`, is now made anew each time as well, unless it's to be disposed of. When `x` announces `Items` with the same collection still in it, `x => new Row(x.Name, new TabView(x, x.Items))` with a disposable `TabView` now makes another `Row` with the same `TabView`, where 8.0.0 told of nothing.

**The callback of `ObserveUsingSynchronizationCallbackEventually`** no longer runs in the execution context of whoever made the copy, but in nobody's. If it needs an `AsyncLocal` or a culture, set it there.

**A lambda which can't be observed** throws `NotSupportedException` as you build the query, even over an empty list. In 8.0.0 that came with the first element.

**Sums and averages.** A sum of whole numbers which doesn't fit its type is a fault in `Evaluation`, where it was a wrong number without one. The average, the greatest and the least of nothing are `null` without a fault, where `null` is possible. Nulls among the values are passed over, as LINQ does. In 8.0.0 a sum over `int?` was always `null`, an average over it threw as you built the query, and one null made the least `null`.

**Lookups.** `lookup[key]` now always takes a key. Where keys were `int`, 8.0.0 took it for a place. The lookup no longer shows a grouping whose last element has left. `lookup.Count` and `foreach` compile without a cast.

**A handler which changes what its own query reads.** Best to post such a change now, so that it's made after the handler has returned. If a handler makes it at once, the query tells of it next, and calls the handler again. Until then the query which called it doesn't show the change. **Look for loops which wait for that, such as `while (open.Count > 3) open[0].IsDone = true;`: they never end now.** The reason is that list controls look at a query while they are being told, so it never shows more than it has told. In return, every handler hears of all changes in order, which 8.0.0 didn't always manage.

**Handlers which never stop answering each other** are ended at some point, with an `InvalidOperationException`.

**Disposing.** You can dispose of a query while others are built on it, and they go on working. They used to stop. But building a new one over it throws an `ObjectDisposedException`.

**Faults of a dictionary's keys.** `OperationFault` has the `ArgumentException` inside an `EvaluationFaultException` now, like every other fault.

**Getters.** A getter which announces the very property it's read by is read forever. 8.0.0 gave up after a few times, with a wrong answer.

## The Other Packages
**`IReadOnlyObservableRangeDictionary<TKey, TValue>` now includes `INotifyPropertyChanged`, and so does `IObservableRangeDictionary<TKey, TValue>`.** If you implement either one, add the `PropertyChanged` event, and raise it for `Count` and for `Item[]` when they change. Only a dictionary whose contents never change can leave it silent. If you only use them, there is nothing to do: `ReadOnlyObservableRangeDictionary<TKey, TValue>` now announces both, so an observed expression that reaches its `Count` through a property, such as `() => view.Columns.Count`, follows it. In 8.0.0 it kept the old count.

In Blazor, `Observed(() => columns.Count)` now renders again when the count of a wrapper changes; before, it never did, even with the wrapper in a local variable.
