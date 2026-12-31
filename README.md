<picture>
<source media="(prefers-color-scheme: dark)" srcset="Extensions-dark.png">
<img src="Extensions.png" alt="Extensions Logo" width="218" height="236">
</picture> 

General utilities to help with stuff in .NET Development, from Epiforge.

Supports `net6.0`, `net7.0`, `net8.0`, `net9.0`, and `net10.0`.


![Azure Pipelines](https://dev.azure.com/epiforge/extensions/_apis/build/status/epiforge.extensions)
![Build](https://img.shields.io/azure-devops/build/epiforge/extensions/4.svg?logo=azuredevops&logoColor=white)
![Tests](https://img.shields.io/azure-devops/tests/epiforge/extensions/4.svg?compact_message=&logo=azuredevops&logoColor=white)
![Coverage](https://img.shields.io/azure-devops/coverage/epiforge/extensions/4?logo=azuredevops)

- [Libraries](#libraries)
  - [ Components](#-components)
    - [Property Change Notification](#property-change-notification)
    - [Disposal](#disposal)
    - [Reflection](#reflection)
    - [Exceptions](#exceptions)
    - [Threading](#threading)
  - [ Collections](#-collections)
    - [Generic](#generic)
    - [ObjectModel](#objectmodel)
    - [Specialized](#specialized)
  - [ Expressions](#-expressions)
    - [Observable Expressions](#observable-expressions)
      - [Following Changes](#following-changes)
      - [When Evaluation Fails](#when-evaluation-fails)
      - [Disposing of an Observation](#disposing-of-an-observation)
      - [What a Getter May Do](#what-a-getter-may-do)
      - [One Thread Changes, or Many Read](#one-thread-changes-or-many-read)
      - [Fields Announce Nothing](#fields-announce-nothing)
      - [What an Expression May Contain](#what-an-expression-may-contain)
      - [The Graph, a Model of Correctness](#the-graph-a-model-of-correctness)
    - [Observable Queries](#observable-queries)
      - [How Observable Queries Work and When to Use Them](#how-observable-queries-work-and-when-to-use-them)
      - [What a Query Announces](#what-a-query-announces)
      - [When a Query Faults](#when-a-query-faults)
      - [When Your Code Throws](#when-your-code-throws)
      - [When a Handler Makes Changes](#when-a-handler-makes-changes)
      - [Keys and Order](#keys-and-order)
      - [Enumerate Rather Than Index](#enumerate-rather-than-index)
      - [Showing a Query on Another Thread](#showing-a-query-on-another-thread)
      - [Patterns This Library Doesn't Support](#patterns-this-library-doesnt-support)
      - [Choosing a Library](#choosing-a-library)
      - [Measured Against Other Libraries](#measured-against-other-libraries)
    - [Ahead-of-Time Compilation](#ahead-of-time-compilation)
  - [ Blazor](#-blazor)
    - [Reactive Components](#reactive-components)
    - [What Can Be Observed](#what-can-be-observed)
    - [What Stays Observed](#what-stays-observed)
    - [When Things Change](#when-things-change)
    - [The Component Lifecycle](#the-component-lifecycle)
    - [Bindings](#bindings)
    - [What It Costs](#what-it-costs)
    - [Measured Against Phork.Blazor.Reactivity](#measured-against-phorkblazorreactivity)
    - [Coming From Phork.Blazor.Reactivity](#coming-from-phorkblazorreactivity)
  - [Platforms](#platforms)
    - [ Windows](#-windows)
- [License](#license)
- [Contributing](#contributing)
- [Acknowledgements](#acknowledgements)

# Libraries

## <img src="Epiforge.Extensions.Components/NuGet.png" width="64" height="64" alt="Components" style="float: left !important; padding-right: 0.5em !important;"> Components
[![Epiforge.Extensions.Components Nuget](https://img.shields.io/nuget/v/Epiforge.Extensions.Components.svg?logo=nuget) ![Downloads](https://img.shields.io/nuget/dt/epiforge.extensions.components)](https://www.nuget.org/packages/Epiforge.Extensions.Components)

### Property Change Notification
This library offers the `PropertyChangeNotifier` class, which you may inherit from to quickly get all the property utilities we're all tired of copying and pasting everywhere.
Just call the protected `OnPropertyChanged` and `OnPropertyChanging` methods at the appropriate times from setters and compiler services will figure out what property you're in.
Or, if all you need to do is set the value of a field, `SetBackedProperty` couldn't make it any easier or convenient to handle that as efficiently as possible.
`DynamicPropertyChangeNotifier` is also available if your class needs to be dynamic.

Be sure to set the protected `Logger` property if you want the abstract class to log what's going on with property change notification.

### Disposal
This library features base classes that handle things we've written a thousand times over, this time involving disposal.
If you want to go with an implementation of the tried and true `IDisposable`, just inherit from `SyncDisposable`.
Want a taste of the new `IAsyncDisposable`? Then, inherit from `AsyncDisposable`.
Or, if you want to support both, there's `Disposable`.
Additionally, if your object needs to be dynamic, you can use `DynamicSyncDisposable`, `DynamicAsyncDisposable`, or `DynamicDisposable`.
Each of these features abstract methods to actually do your disposal.
On `Disposable` and `DynamicDisposable`, the asynchronous one, `DisposeAsyncCore`, is virtual and defaults to the synchronous `Dispose(bool)`, so a type whose cleanup is entirely synchronous only writes it once.
On `AsyncDisposable` and `DynamicAsyncDisposable` it stays abstract, because there is no synchronous path for it to delegate to.
But all of the base classes feature:

* proper implementation of the finalizer and use of `GC.SuppressFinalize`
* monitored access to disposal to ensure it can't happen twice
* the ability to override or "cancel" disposal by returning false from the abstract methods (e.g. you're reference counting and only want to dispose when your counter reaches zero)
* handlers of `Disposing` and `Disposed` which all run even where one throws, and a disposal which finishes even where a `Disposing` handler throws, with the first exception thrown once it has
* a protected `ThrowIfDisposed` method you can call to before doing anything that requires you haven't been disposed
* an `IsDisposed` property the value (and change notifications) of which are handled for you

This library provides the `IDisposalStatus` interface, which defines the `IsDisposed` property and all the base classes implement it.
This library also provides the `INotifyDisposing`, `INotifyDisposed`, and `INotifyDisposalOverridden` interfaces, which add events that notify of these occurrences.

Be sure to set the protected `Logger` property if you want the abstract class to log what's going on with disposal.

### Reflection
This library has useful tools for when you can't be certain of some things at compile time, such as types, methods, etc.
While .NET reflection is immensely powerful, prior to .NET 7, it's not very quick.
To address this, this library offers the following extension methods which will emit IL, generate delegates, and cache them for expedited use of Reflection:

* `ConstructorInfo.FastInvoke`: call a constructor only known at runtime quickly
* `MethodInfo.FastInvoke`: call a method only known at runtime quickly
* `PropertyInfo.FastGetValue`: get the value of a property only known at runtime quickly
* `PropertyInfo.FastSetValue`: set the value of a property only known at runtime quickly
* `Type.FastDefault`: get the default value of a type only known at runtime quickly
* `Type.GetImplementationEvents`: searches for the events of a type, including interfaces and interface inheritance
* `Type.GetImplementationMethods`: searches for the methods of a type, including interfaces and interface inheritance
* `Type.GetImplementationProperties`: searches for the properties of a type, including interfaces and interface inheritance

`FastGetValue` and `FastSetValue` simply call the built-in methods, which are optimized from .NET 7 on.

This library also offers `FastComparer` and `FastEqualityComparer`, which implement `IComparer` and `IEqualityComparer`, respectively, but quickly use the methods of `Comparer<>.Default` and `EqualityComparer<>.Default`, respectively, to do their work.

Where the runtime cannot generate code, as under Native AOT and on iOS, these methods, `FastComparer` and `FastEqualityComparer` invoke, construct and compare through reflection instead, with the same results, including comparisons which honor a type's own `IComparable<T>` or `IEquatable<T>` as the default comparers do; `GetImplementationEvents`, `GetImplementationMethods` and `GetImplementationProperties` are annotated as reflecting over members which trimming may remove.

In addition (pun intended), this library offers `GenericAddition`, `GenericSubtraction`, `GenericMultiplication`, and `GenericDivision`, which will produce delegates that will perform the respective operations with values of supplied generic type arguments.

### Exceptions
This library provides extension methods for dealing with exceptions:

* `GetFullDetails` - creates a representation of an exception and all of its inner exceptions, including exception types, messages, and stack traces, and traversing multiple inner exceptions in the case of `AggregateException` and `ReflectionTypeLoadException`

### Threading
This library provides classes for use in threading scenarios:

* `AsyncSynchronizationContext` - A SynchronizationContext that uses the Task Parallel Library (TPL) to process callbacks asynchronously

---

## <img src="Epiforge.Extensions.Collections/NuGet.png" width="64" height="64" alt="Collections" style="float: left !important; padding-right: 0.5em !important;"> Collections
[![Epiforge.Extensions.Collections Nuget](https://img.shields.io/nuget/v/Epiforge.Extensions.Collections.svg?logo=nuget) ![Downloads](https://img.shields.io/nuget/dt/epiforge.extensions.collections)](https://www.nuget.org/packages/Epiforge.Extensions.Collections)

This library provides a number of extension methods for collections and dictionaries:

* `EnumerableExtensions`, providing:
  * `FindIndex` - Finds the index of the first element in the source that satisfies the specified predicate
  * `FindLastIndex` - Finds the index of the last element in the source that satisfies the specified predicate
  * `FindIndicies` - Finds the indicies of the elements in the source that satisfy the specified predicate
  * `IndexOf` - Finds the first index of the specified item in the source
  * `LastIndexOf` - Finds the last index of the specified item in the source
  * `IndiciesOf` - Finds the indicies of the specified item in the source
* `DictionaryExtensions`, providing:
  * `GetOrAdd` - Adds a key/value pair to the specified `IDictionary` or `IDictionary<TKey, TValue>` by using the specified function if the key does not already exist (returns the new value, or the existing value if the key exists)
  * `TryRemove` - Attempts to remove and return the value that has the specified key from the specified `IDictionary` or `IDictionary<TKey, TValue>`

### Generic
* `ReadOnlyDictionary<TKey, TValue>` is a read-only wrapper for any classes implementing `IReadOnlyDictionary<TKey, TValue>`
* `ReadOnlyRangeDictionary<TKey, TValue>` is a read-only wrapper for any classes implementing `IReadOnlyRangeDictionary<TKey, TValue>`
* `ReadOnlyConcurrentDictionary<TKey, TValue>` is a read-only wrapper for `ObservableConcurrentDictionary<TKey, TValue>`
* `ReversedComparer<T>` is a comparer that reverses the comparison of another comparer (this is useful when you want to sort a list in the opposite order of the default sort order)
* `IHashKeys<TKey>` is implemented by keyed data structures that use an `IEqualityComparer<TKey>` to decide key equality, so that a consumer can discover the comparer a dictionary is actually using rather than assume the default (the observable queries in `Epiforge.Extensions.Expressions` do exactly this)
* `PrefixWeightedSequence<T>` is a sequence in which every position carries a weight. Insertion, removal, movement, and changing a weight are all logarithmic in the number of positions, as is finding a position by index, by the sum of the weights before it, or by which position a given offset falls within. `PrefixWeightedSequenceNode<T>` is the handle to a position and remains valid for as long as its item remains in the sequence, so you can hold onto one instead of re-finding an index after every change. To insert or remove a run of items, `InsertRange` and `RemoveRange` take the whole run at once, rearranging the tree once rather than once per item, and return the nodes of the items they inserted or removed, in order.

### ObjectModel
* `ObservableDictionary<TKey, TValue>`, `ObservableSortedDictionary<TKey, TValue>`, `ObservableConcurrentDictionary<TKey, TValue>` are counterparts to the BCL's `Dictionary<TKey, TValue>`, `SortedDictionary<TKey, TValue>`, and `ConcurrentDictionary<TKey, TValue>`, respectively, that implement the also included `IRangeDictionary<TKey, TValue>` and `INotifyDictionaryChanged<TKey, TValue>`. Ever want to add multiple items to a dictionary at once... or keep an eye on what's being done to it? Now you can.
* `ObservableRangeCollection<T>` is a counterpart to the BCL's `ObservableCollection<T>` which implements:
  * `AddRange` - Adds objects to the end of the collection
  * `GetAndRemoveAll` - Removes all object from the collection that satisfy a predicate
  * `GetAndRemoveAt` - Gets the element at the specified index and removes it from the collection
  * `GetRange` - Gets the elements in the range starting at the specified index and of the specified length
  * `InsertRange` - Inserts elements into the collection at the specified index
  * `MoveRange` - Moves the items at the specified index to a new location in the collection
  * `RemoveAll` - Removes all object from the collection that satisfy a predicate
  * `RemoveRange` - Removes the specified items from the collection *or* removes the specified range of items from the collection
  * `ReplaceAll` - Replace all items in the collection with the items in the specified collection
  * `ReplaceRange` - Replaces the specified range of items from the collection with the items in the specified collection
  * `Reset` - Resets the collection with the specified collection of items
* `ReadOnlyObservableRangeDictionary<TKey, TValue>` is a read-only wrapper for any classes implementing `IReadOnlyObservableRangeDictionary<TKey, TValue>`. It subscribes to what it wraps, so dispose of it when you are done with it.
* `ReadOnlyObservableRangeCollection<T>` is a read-only wrapper for any classes implementing `IReadOnlyObservableRangeCollection<T>`. It subscribes to what it wraps, so dispose of it when you are done with it.
* `ObservableRangeCollection<T>`, `ObservableDictionary<TKey, TValue>` and `ObservableSortedDictionary<TKey, TValue>` announce `Count` as changed before the notification describing the change it belongs to, the dictionaries having announced it as changing first, while it still read what it was; and when one change takes several notifications to describe, as a `ReplaceRange` given a different number of elements does, each is delivered while the collection is as that notification leaves it, so a handler reading the collection finds what it has been told.

### Specialized
* `EquatableList<T>` is an immutable list of items which may be compared with other instances of the same type and produces a hash code based on the permutation of its contents
* `NullableKeyDictionary<TKey, TValue>` and `NullableKeySortedDictionary<TKey, TValue>` are very slim implementations of `IDictionary<TKey, TValue>` that allow a single null key (useful for some edge cases in which a null key is simply going to happen and you need to be able to deal with it; otherwise, use other dictionary classes)
* `OrderedHashSet<T>` is a counterpart to the BCL's `HashSet<T>` that maintains the order of the elements in the set. All operations are still *O(1)*, just like the original, but if you enumerate over it you will get elements in the exact order they were added. There are also methods for manipulating the order

---

## <img src="Epiforge.Extensions.Expressions/NuGet.png" width="64" height="64" alt="Expressions" style="float: left !important; padding-right: 0.5em !important;"> Expressions
[![Epiforge.Extensions.Expressions Nuget](https://img.shields.io/nuget/v/Epiforge.Extensions.Expressions.svg?logo=nuget) ![Downloads](https://img.shields.io/nuget/dt/epiforge.extensions.expressions)](https://www.nuget.org/packages/Epiforge.Extensions.Expressions)

This library has useful tools for dealing with expressions:

* `ExpressionEqualityComparer` - Compares expression trees for equality; `ExpressionEqualityComparer.Default` is the one to use
* `ExpressionExtensions`, providing:
  * `SubstituteMethods` - Recursively scans an expression tree to replace invocations of specific methods with replacement methods

### Observable Expressions
Upgrading from 8.0.0? [UPGRADING.md](https://github.com/Epiforge/Extensions/blob/main/UPGRADING.md) tells you what to look out for, beside the release notes. Above all: a query may no longer be built or read while another thread changes what it is made from. Some things also take longer than in 8.0.0: a change which moves an element to another group about twice as long, adding an element to a grouping and removing it again 1.6 to 1.8 times as long, a change of a property which no lambda reads 2.5 to 2.9 times as long, and one which leaves the result of a filter, a projection or a grouping as it was 1.8 to 2.3 times as long. A change which alters a filter, an ordering or a projection takes 0.52 to 0.78 times as long.

An `ExpressionObserver` accepts a `LambdaExpression` and arguments to pass to it, dissects the lambda's body, and hooks into change notification events for properties (`INotifyPropertyChanged`), collections (`INotifyCollectionChanged`), and dictionaries (`Epiforge.Extensions.Collections.INotifyDictionaryChanged`).

```csharp
// Employee implements INotifyPropertyChanged
var elizabeth = Employee.GetByName("Elizabeth");
var observer = new ExpressionObserver();
var expr = observer.Observe(e => e.Name.Length, elizabeth);
// expr subscribed to elizabeth's PropertyChanged
```

#### Following Changes
As anything the expression reads changes, the expression re-evaluates, and its `Evaluation` property may change with it.

```csharp
var elizabeth = Employee.GetByName("Elizabeth");
var observer = new ExpressionObserver();
var expr = observer.Observe(e => e.Name.Length, elizabeth);
// expr.Evaluation.Result == 9
elizabeth.Name = "Lizzy";
// expr.Evaluation.Result == 5
```

An observable expression raises property change events of its own, and listening for them is the point of having one.

```csharp
var elizabeth = Employee.GetByName("Elizabeth");
var observer = new ExpressionObserver();
var expr = observer.Observe(e => e.Name.Length, elizabeth);
expr.PropertyChanged += (sender, e) =>
{
    if (e.PropertyName == "Evaluation")
    {
        var (fault, result) = expr.Evaluation;
        if (fault is not null)
        {
            // handle the fault
        }
        else
        {
            // use the result
        }
    }
};
```

While an expression is working out its new value it can pass through results that were never simultaneously true of its inputs; an addition whose two operands both derive from the same property has to compute one of them before the other. You are not told about those. There is one exception: where one change reaches an expression through several queries, as in `() => fast.Count + slow.Count`, you can be told a result in between, and then the right one. A method your expression calls can also be called with such a result, so give it no side effects.

Nor are you told anything at all when a change leaves the value where it found it. A value counts as unchanged only if nothing could tell the two apart: an object if it's the same object, a text if it has the same letters, and a number or a structure if it holds the same, so that `1.0m` and `1.00m` differ. That is decided before `PropertyChanging` rather than after — so a handler for that event still reads the previous value, and a pair of events always means the value really moved.

#### When Evaluation Fails
An exception can arise long after an observable expression was created, because something it reads changed. It is not thrown; it becomes the `Fault` of the expression's evaluation.

```csharp
var elizabeth = Employee.GetByName("Elizabeth");
var observer = new ExpressionObserver();
var expr = observer.Observe(e => e.Name.Length, elizabeth);
// expr.Evaluation.Fault is null
elizabeth.Name = null;
// expr.Evaluation.Fault is NullReferenceException
```

An expression tree built at run time can also catch a fault with `Expression.TryCatch`, which C# will not write in a lambda. Whatever the `try` and its catch blocks read is followed.

#### Disposing of an Observation

When you dispose of an observable expression, it disconnects from all the events it subscribed to.

```csharp
var elizabeth = Employee.GetByName("Elizabeth");
var observer = new ExpressionObserver();
using (var expr = observer.Observe(e => e.Name.Length, elizabeth))
{
    // expr subscribed to elizabeth's PropertyChanged
}
// expr unsubscribed from elizabeth's PropertyChanged
```

What your expression makes is disposed of for you, once it's no longer needed. That goes for what it makes with `new`, and for what a method returns if the method says so:

```csharp
[return: DisposeWhenDiscarded]
public static Portrait LoadPortrait(string path) =>
    new(path);
```

What any other method returns is left alone, since the library can't know whom it belongs to. If you can't mark a method because it isn't yours, make an `ExpressionObserverOptions`, name the method with `AddMethodReturnValueDisposal`, and give the options to your observer. There are others for properties, constructors and whole expressions. The attribute goes on the getter of a property in the same way: `public Portrait Portrait { [return: DisposeWhenDiscarded] get => new(Path); }`. What it returned is kept until the property is announced, so raise `PropertyChanged` when there is another. What a method returned is kept until its object or its arguments are others. **Return something new at each call. If you hand out something shared, count each call as a use and each `Dispose` as its end,** since each call has its own `Dispose`, also if it returned the same object again. If the method implements one of an interface, mark it in both places. An expression which calls the method through the interface sees only the interface's mark.

**Each element gets an object of its own,** also when the expression makes it from nothing of the element, as in `x => new Row(x, new Portrait(app.DefaultPath))`. The library disposes of the `Row` and of the `Portrait` by itself. So `Row` mustn't dispose of the portrait it was given: if only the row is made anew, the new one gets the same portrait. Only a query which your expression makes from nothing of the element is shared, and it lives until no element shows it any more.

**An object which is to be disposed of stays as long as its constructor is given the same.** Any other is made anew whenever the expression is evaluated again. In `x => new Row(x.Name, new TabView(x, x.Items))`, another name makes a new `Row`. It gets the same `TabView` if that is to be disposed of, and a new one if not. So if an object's state matters, make it disposable, or make it from the element alone in an expression which reads nothing else, as in `x => new TabView(x)`.

**It also stays while the expression doesn't get to it.** In `x => x.IsSelected ? new Details(x) : null`, the `Details` is kept when `x` is no longer selected, and shown again once it is. It's disposed of when `x` leaves the list, or when it's replaced. Queries which your expression makes there stay as well, and go on following what announces its changes. Nothing new is made there meanwhile.

What changes inside `x.Items` makes neither anew, since it's still the same collection. **A captured collection counts as changed when its contents change,** since nobody else can say so: `x` can announce that there's another in `Items`, but nobody announces anything for a variable. So `x => new TabView(x, items)` with a captured `items` makes another `TabView` whenever an item is added. The same goes for the element or the argument itself, if that is a collection: `group => new Total(group)` makes another `Total` whenever the group changes. And it goes for a query which the expression makes: `x => new TabView(x, all.ObserveTake(9))` makes another `TabView` whenever that query changes.

An old object which is replaced is disposed of only after everybody has been told of the change. So a handler can go on using a value it has just seen replaced until it returns.

An object which copies a collection of the element as it's made goes on showing what was in it then: `new HashSet<int>(x.Items).Contains(9)` doesn't notice a 9 which is added later. Any of these does:
* Call a method on the collection, as in `x.Items.Contains(9)`.
* Give the constructor what a method makes of the collection, as in `new HashSet<int>(x.Items.ToList())`. The method is called again when the contents change, and also whenever the expression is evaluated for another reason. Each time it returns another list, so the object is made anew.
* Have `x` announce another collection in `Items`.

The library can't know that a method hands on what it was given: `new TabView(x, items.AsEnumerable())` with a captured `items` doesn't notice an added item, but `new TabView(x, items)` does.

Three limits:
* An object which implements `IAsyncDisposable` is disposed of asynchronously, on the thread which made the change, which doesn't wait for the end. With `PreferAsyncDisposal` set to `false` on the options, one which implements `IDisposable` as well is disposed of at once. With `BlockOnAsyncDisposal`, the change waits.
* Something to be disposed of can't be made with an initializer, as in `new Portrait(e.Path) { Width = e.Width }`. This is refused too. Give the constructor what it needs instead.
* Make a key which is to be disposed of in the expression of the `ObserveGroupBy` itself. Then it stays as long as the grouping. If a query below made it, it's disposed of when its element leaves, and the grouping goes on showing it.

#### What a Getter May Do
Reading a property should never change what a caller can see of an object. Loading or caching in a getter is fine, as long as nobody could tell. In `x => x.Rank + app.Prices.Total + app.Prices.LineCount`, suppose reading `LineCount` loads the prices, and `Total` shows 0 until something has. You can go on seeing that 0.

Have `Total` load the prices too, or load them before you observe. If you can do neither, raise `PropertyChanged` for `Total` once the getter has returned, not from within it; the 0 shows until then. The same goes for a method your expression calls.

A getter must not announce the very property it's read by. It would be read again for that, and announce it again, and never stop.

#### One Thread Changes, or Many Read
**Any number of threads may read and build observations and queries at the same time. Or one thread may change what they observe. Never both at once.** Separate lists may change at the same time, one list may not.

That goes for building too: a query made while another thread changes what it's made over may throw, such as an `IndexOutOfRangeException`, or, rarely, give wrong results from then on, which nothing tells you of. Build it under the same lock as the changes, or keep what each thread changes apart. 8.0.0 and 9.0.0 allowed this; 10.0.0 doesn't.

Disposing is free of that rule: any thread may dispose of an observation or a query at any time. If another thread is then changing anything which the same observer observes, `Dispose` doesn't wait. What you disposed of may still tell until that change is over and all its handlers have returned, and what its expression made is disposed of then, on that thread. That goes also for a query which you dispose of together with an expression made over it, even if the two belong to different observers: the query's lambda may still be called until that change ends; afterward nothing calls it.

The rule goes for what a query or an observation reads, not for the observer: threads of one observer may each change lists and objects of their own at the same time, as long as nothing reads what two of them change. Meanwhile any thread, also a handler of such a change, may build, read and dispose of queries over what nobody is changing, equal ones too. What is disposed of while several threads change something is done with by whichever of them ends last, so what your lambdas made may be disposed of on another thread than the one which made it.

The library takes no locks for you while something changes. A change is taken on the thread which makes it, and when your setter returns, every observation and query has taken it and every handler has been called.

In most apps everything happens on the user interface thread, and there is nothing to do. If several threads change your objects, or read what is made of them while they change, you have two ways:
* **Hand every change to one thread,** such as that of the user interface, by posting it there.
* **Take a lock of your own** around each change, and around whatever reads or builds meanwhile. A `ReaderWriterLockSlim` fits this rule exactly.

What breaks this rule isn't detected. Results can then be wrong from there on without a report.

To show on one thread what another one changes, see [Showing a Query on Another Thread](#showing-a-query-on-another-thread).

#### Fields Announce Nothing
Nobody is told when a field changes, so the library can't follow one. That's so for a captured local, a field of your own class and a static field alike, and also for a static property and for any property which doesn't announce its changes. When such a value is read again isn't promised: it may be once something else has your expression evaluated again, or later. Until then, the result is the old one.

```csharp
var threshold = low;
using var expr = observer.Observe(e => e.Salary > threshold.Amount, elizabeth);
threshold = high;        // announces nothing: expr is still comparing against low,
                         // and nothing says when it will compare against high
```

If you want the comparison to follow the value, make it a property of an object that notifies, and read that instead. If you want it to stay as it is, copy it to a local which nobody assigns again, and capture that.

The same goes for `e => e.Hired < DateTime.Now`: it's worked out when `Hired` changes, and not as time goes by.

If an observation reads two others, and both of those read a fourth, it's evaluated once for each of the two when the fourth changes. Ten such levels on top of each other are 1,024 evaluations of the last, so read what they share in one expression where you can.

A method is called again each time your expression is evaluated, unless it makes something to be disposed of. Where once is enough, make the call before you build the observation or the query, and capture what it returned. Properties of captured objects are different: when a query goes through all its elements, it reads one which announces its changes, such as `clock.Now`, once for all of them. If what is worked out from it alone stays the same, as the day does at most ticks of a clock, no element is evaluated again. An object which announces all its properties at once, by an empty name, has every element evaluated again whose expression calls methods, so name the one which changed.

#### What an Expression May Contain
Nearly everything C# lets you write in an expression tree is followed: properties, indexers, operators, conditions, method calls, constructors, and initializers of objects, arrays and lists. Three kinds of thing are worth knowing.

**Followed, though it's easy to miss:**
* A collection your expression calls a method on or hands to one, as in `x => x.Items.Contains(9)` or `x => x.Items.Any()`. When its contents change, the method is called again.
* A query you make inside the lambda, as in `x => collectionObserver.ObserveReadOnlyList(x.Items).ObserveCount(i => i > 3).Evaluation.Result`. It's kept as long as it's needed, and disposed of for you.

**Refused with a `NotSupportedException`,** as you build the observation or the query:
* A lambda inside the lambda, such as `x => x.Items.Any(i => i > 3)`. Use a query for it, as above.
* Blocks, loops, `switch` and `goto`, which only an expression tree built at run time can contain.

**Accepted, but followed only in part:**
* A method sees more than the library does. What `x.Describe()` reads inside isn't followed, only `x` itself and what you hand the method. Have the expression read what matters, as in `x => Describe(x.Name, x.Rank)`. Equal queries over the same list may share their work, so the result of a method should follow from what it's handed, and not from who asks. A method which looks something up in a place that announces nothing may show a second reader the earlier answer.
* The same goes for a delegate which you call or pass on.

**An expression you build yourself** is compiled once for all which are alike but for what they capture. A value written into the tree, as with `Expression.Constant("Smith")`, makes it another expression, which is compiled anew. If there are many such values, put them in an object and read its property instead.

An observer keeps what it compiled, and the library keeps some of the types it has shown. So don't count on unloading an assembly whose types you have observed.

#### The Graph, a Model of Correctness
With `UseObservationAcceleration = false` in the options, your expressions are observed by a graph with a node for each of their parts. It will perform poorly by comparison, and it's really there to serve as a model of correctness: what the library does by default is held against it at each release. [Its page](Design/graph.md) shows how to walk it, how to run the comparison, and where the two differ on purpose. Don't use it in production.

### Observable Queries
This library provides re-implementations of LINQ operations, but instead of returning `IEnumerable<T>`s and simple values, these return `IObservableCollectionQuery<T>`s, `IObservableDictionaryQuery<TKey, TValue>`s, and `IObservableScalarQuery<T>`s.
This is because, unlike traditional LINQ operations, these implementations continuously update their results until those results are disposed.
What they hand back is a read-only view of the source: change the source, and the query brings itself up to date. Queries do not implement the mutating range collection and dictionary interfaces, because a query result is not somewhere you put things.

A query updates when:

* the source is enumerable, implements `INotifyCollectionChanged`, and raises a `CollectionChanged` event
* the source is a dictionary, implements `Epiforge.Extensions.Collections.INotifyDictionaryChanged<TKey, TValue>`, and raises a `DictionaryChanged` event
* the elements in the enumerable (or the values in the dictionary) implement `INotifyPropertyChanged` and raise a `PropertyChanged` event
* a reference enclosed by a selector or a predicate passed to the method implements `INotifyCollectionChanged`, `Epiforge.Extensions.Collections.INotifyDictionaryChanged<TKey, TValue>`, or `INotifyPropertyChanged` and raises one of their events

That last one might be a little surprising, but it is because every selector and predicate passed to an Observable Query method becomes an observable expression (see above).
This means that you cannot pass one that an `ExpressionObserver` cannot observe (for example, a lambda expression that cannot be converted to an expression tree or that contains nodes that are unsupported): the query throws `NotSupportedException` as it is built, whatever its source holds, as observing the lambda by itself would.
In exchange, all of the notification plumbing is handled for you.

Suppose, for example, you're working on an app that displays a list of notes and you want the notes to be shown in descending order of when they were last edited.

```csharp
var notes = new ObservableCollection<Note>();
var collectionObserver = new CollectionObserver();

var observedNotes = collectionObserver.ObserveReadOnlyList(notes);
var orderedNotes = observedNotes.ObserveOrderBy(note => note.LastEdited, isDescending: true);
var shownNotes = orderedNotes.ObserveIndividualChanges();
notesViewControl.ItemsSource = shownNotes;
```

From then on, as you add `Note`s to the `notes` observable collection, the `IObservableCollectionQuery<Note>` named `orderedNotes` will be kept ordered so that `notesViewControl` displays them in the preferred order.

Bind a WPF or MAUI list control to `query.ObserveIndividualChanges()` rather than to the query. It announces one item at a time. A query by itself can announce several items at once, which WPF's list controls refuse. If you make a copy for the user interface's thread, `ObserveIndividualChanges()` goes before the copy, as in `query.ObserveIndividualChanges().ObserveUsingSynchronizationContextEventually(screen)`, and you bind to the copy.

Since queries subscribe to events for you, you need to call `Dispose` on them when you no longer need them.

```csharp
void Page_Unload(object? sender, EventArgs e)
{
    shownNotes.Dispose();
    orderedNotes.Dispose();
    observedNotes.Dispose();
}
```

A query you build over another holds on to it. You can dispose of the lower one first, and it goes on working for those above it until they are disposed of, too. You can't build anything new over it, though. That throws an `ObjectDisposedException`.

#### How Observable Queries Work and When to Use Them
It is worth being plain about what kind of thing this is, because "LINQ, but observable" undersells it and sets the wrong expectations.

A LINQ query is a description of a computation you run. Run it again and it does all of the work again. An Observable Query is not re-run. It is a small machine that holds the answer and repairs it, so when something changes, only the parts of the answer that depended on that thing are recomputed. The work is proportional to what changed rather than to how much data you have. If you want the name the literature uses for this idea, it is incremental, or self-adjusting, computation.

Three things that might otherwise look like arbitrary restrictions fall straight out of that:
1. Your selectors and predicates have to be expression trees rather than delegates because the machine has to read them to find out what they depend on. A delegate is opaque; there is nothing in it to subscribe to.
2. You have to dispose of a query because it is holding subscriptions to everything it depends on, and those subscriptions are the entire reason the answer stays right.
3. Faults reach you through `OperationFault` instead of being thrown, because the evaluation that failed happened later, on whichever thread evaluated the change. By then there is no call of yours left on the stack to throw out of.

What is not free is construction. Building the machine means reading every element and listening to it, so it is proportional to the size of the collection. So build a query once and hold onto it. Do not build one per frame, per request, or per keystroke. The bargain is that you pay up front and then stop paying to read.

If you need the same query in two places, build it once and use it in both where you can. If you build it twice over the same query, equal filters, orderings, casts, projections, flattenings, groupings and lookups still do their work only once, and each place disposes of its own. A query you make inside a handler shows what has been announced so far, so it does its work anew if an equal one hasn't heard of the change yet. That goes only for lambdas which read no captured local, field that can be assigned, static property or array, since those can change without anybody being told. Two of these aren't noticed, so a query built anew may show old values while an equal one is still there: an entry of an array of several dimensions, as in `x => x.Grid[0, 0]`, and what is read by a lambda which is kept in a `readonly` field and given to a method. A handler on a grouping may go on being called after you disposed of yours, until the last place which has an equal one does. Projections which make something with `new`, or get it from a query or from what is marked with `[DisposeWhenDiscarded]`, do their work each time, so that each place has objects of its own. An `ObserveSelectMany` is shared if its lambda is one call or property which is given only the element, what that has, and constants, as in `x => x.Rows` or `x => RowsOf(x)`. Then both places may be given the same rows, also where `RowsOf` makes them, and what it made is disposed of once neither needs it. A place which needs rows of its own makes them in its own lambda. Other queries, such as sums, do their work each time too. Building a filter anew doesn't refresh it while an equal one is still there: if `Limit` in `x => x.Rank > app.Limit` is a property which doesn't announce its changes, the new filter shows what the old one does. So it does if the lambda reads a `readonly HashSet<T>` in which something changed, or threw for an element. Have the property announce its changes, use a set that announces them, or dispose of the old filter before you build the new one. All queries over one list share how they listen to its elements, though: however many there are, each element has one handler for all of them.

The same goes for the lambdas you hand it. C# makes a new expression tree every time a line with a lambda written inline runs, and that takes time and memory before the library has even read it. An `ExpressionObserver` also remembers what it read of a lambda with arguments, but only by its instance. So when you build queries over many collections, a query per row or per entity, keep each selector and predicate in a `static readonly` field and pass the same one every time. Building a filter over each of a thousand lists of ten and disposing of it took 2.8 ms and 4.2 MB with a lambda kept, and 3.1 ms and 4.9 MB with one written inline, on one PC with .NET 10.

Which is also how to decide whether you want one. If you compute a result once and move on, plain LINQ is cheaper and simpler, and you should use it. If a result has to stay correct across a long run of small changes, such as a list someone is looking at, a running total, or a filter someone is typing into, that is what these are for.

#### What a Query Announces
A query announces each change as a collection which changes in place does. `Count` is announced as changing while it still reads what it was, and as changed once it reads what the change leaves, before the notification describing the change. It isn't announced when a notification leaves it as it was. `Item[]` is announced each time, so a binding to `query[0]` keeps up. Whenever you're told something, the query reads as that notification leaves it.

One change of your list can take a query several notifications. When something is inserted at the start of a list, `ObserveTake(10)` first tells of the element which leaves, and then of the one which joins. Whatever is worked out from a query, such as `ObserveSum` or an observed expression, is told once, after the last of them.

Elements next to each other which come, go or move together are told as one change. When the threshold in `x => x.Rank >= app.Threshold` moves, a filter tells of each run of neighbors which leaves, and not of each element.

A reset is told only when your list tells of one, or when it announces a change in a way which can't be followed, such as without an index. Then the query reads the list again. Where only one of the lists inside an `ObserveSelectMany` is reset, the query tells what differs.

When an element's property gets a new object equal to the one it had, by its own `Equals`, a projection tells nothing. It keeps the old one, and what is built on the projection goes on reading and hearing that. If your `Equals` ignores something which matters to your queries, have it say so. A new object which is to be disposed of is disposed of at once in that case. But where an equal one comes from another place, as `ObserveFirst` finds when the first element leaves, the old one may be disposed of. There the comparer decides only for types which can hold nothing to be disposed of: numbers, texts, dates, and structures and anonymous types of these. Any other object counts as the same only if it is the same one, so the new one is told and shown, equal records too.

#### When a Query Faults
The expressions a query evaluates are not yours to see, so their faults reach you through the query instead: every collection and dictionary query has an `OperationFault` property. While an expression goes on throwing an exception of the same type with the same message, you are told once.
Subscribe to its `PropertyChanging` and `PropertyChanged` events to be told when one of its expressions, or one of a query below it, runs into a problem.
It is an `EvaluationFaultException`, whose `Element` is the element in question and whose `InnerException` is what your expression threw. If there is more than one fault in play, the value of `OperationFault` is an `AggregateException` of them.

An element whose fault keeps a query from placing it is left out: by a filter, an ordering, a grouping, or a dictionary. That includes a comparer, an `Equals`, a `GetHashCode` or a `CompareTo` of yours which throws. A projection shows the default of its type for the element. Once the expression no longer throws, the element is back where it belongs.

A query of one value, such as `ObserveSum` or `ObserveFirst`, has its fault in `Evaluation`. While there is one, the result is the default of its type, even if only one element of many is at fault. So look at `Evaluation.Fault` before you use `Evaluation.Result`, also in an expression which reads it.
* A sum of whole numbers or of `decimal` which doesn't fit its type is an `OverflowException`, as in LINQ, and is right again once it fits.
* The average, the first and the last of nothing are faults, and so are the greatest and the least, unless they can be `null`. They are `null` then.
* An average has the type of its elements, so that of whole numbers is a whole number. For a more exact one, use `ObserveAverage(x => (double)x.Rank)`.

A sum of `double` or `float` keeps a running total, so what is rounded off stays lost, even after the element which caused it has gone. Where that matters, use `decimal`.

#### When Your Code Throws
An expression which throws is a fault, as above. But the library calls other code of yours too: the handlers of its events, the `Dispose` of values it made, the `add` and `remove` accessors of events it listens to, and the context or callback you show a query with. When one of those throws, the library catches the exception, finishes what it was doing, and calls the handlers still to come. Whoever changed the data doesn't hear of it. The observer reports it to you instead:

```csharp
var collectionObserver = new CollectionObserver();
collectionObserver.UnhandledException += (sender, e) =>
{
    logger.LogError(e.Exception, "{Kind}", e.Kind);
    e.Handled = true;
};
```

**A report which no handler marks as `Handled` is thrown on the thread pool, which ends your program.** So subscribe as you create the observer. A `CollectionObserver` reports for its queries, and an `ExpressionObserver` for the observations you make with it.

`Kind` says what threw:

* `ConsumerHandler`: a handler of an event of a query or an observation.
* `ValueDisposal`: the `Dispose` or `DisposeAsync` of something your expression made, also when nobody waits for the latter.
* `EventAccessor`: the `add` or `remove` accessor of an event. An object which refused a handler isn't followed until something else reads it as well, since it's asked again then.
* `ConsumerSynchronization`: the context or callback you show a query with. The changes wait for the next one.
* `OwnerOutOfStep`: a collection of yours which couldn't be read. The query keeps what it had until the collection announces its next change.

Later releases may add kinds, so have your handler expect one it doesn't know.

#### When a Handler Makes Changes
**Best not to change what a query reads from inside that query's own change handler.** Post the change instead, so that it's made after the handler has returned. Say that at most three tasks may be open:

```csharp
open.CollectionChanged += (_, _) =>
    screen.Post(_ =>
    {
        foreach (var task in open.Take(open.Count - 3).ToList())
            task.IsDone = true;
    }, null);
```

If a handler does make such a change, the query tells of it next, once all its handlers have heard of the one under way, and your handler is called again. So all handlers of one query hear of both changes in the same order, and every query ends right. Until then the query which called the handler doesn't show the change.

**So never write a loop which waits for it, because it never ends.** With `while (open.Count > 3) open[0].IsDone = true;` in a handler of `open`, the app hangs.

The reason is that others look at the query while they are being told. A list control which hears of a new element at index 3 looks for it there. If the query already showed the next change, the element could be somewhere else by then, and the control might throw. So **a query never shows more than it has told.**

There is no such order between the handlers of different queries, since a query which isn't telling of anything takes the change of an element at once, and shows it. Say that a handler of `all` selects each new element, and that `selected` is `all.ObserveWhere(item => item.IsSelected)`. Then the handlers of `selected` hear of that element before the other handlers of `all` hear that it's new. So have a handler go by the query which called it. A change of the list itself waits until every query over that list has told of the one before.

A handler can only change the list itself as long as that allows it. An `ObservableCollection<T>` refuses to be changed while it tells of a change, once more than one handler listens to it. One `CollectionObserver` is one handler, however many queries it has, but a control bound to the list or a second observer is another. The change is lost then, and `UnhandledException` has an `InvalidOperationException`. That's one more reason to post it.

A `PropertyChanged` or `CollectionChanged` handler of your own, which you added to an object before any query followed it, is called before the queries hear of the change. If it reads a query, it finds what was there before, and so may a query it builds, if an equal one exists already. So read queries in handlers of the queries themselves, or once the change is over.

If handlers answer each change with another and never stop, the library ends it at some point, after far more rounds than an app has a use for. The change which began it then throws an `InvalidOperationException`, or, if a handler made that change, it's reported on `UnhandledException`. The queries over that list may be out of date then, so dispose of them and build them anew. How long it takes to get there depends on your handlers, and can be minutes. If each change is answered with more than one, what waits grows with each round, and the program runs out of memory instead.

#### Keys and Order
Everything stands where LINQ would put it:
* `ObserveOrderBy` leaves elements with equal keys in the order they have in the list.
* `ObserveGroupBy` and `ObserveToLookup` order groupings by the first element of each, and the elements of a grouping as the list has them. So a change near the start of a list can move a grouping.
* `ObserveDistinct` shows the first of all elements which are equal, in its place.

The indexer of a lookup takes a key and never a place, even where keys are `int`. It yields the grouping of any key, also while no element has that key, and it's always the same one. The lookup itself shows only groupings which have elements. A lookup is a collection and a dictionary at once, so C# can't tell which you mean in `lookup.Select(...)`. Use a `foreach`, or say which with a cast.

Dictionary queries adopt the key comparer of the dictionary they observe, so a query over a case-insensitive dictionary is itself case-insensitive, and so is what `ObserveWhere` makes of it. `ObserveSelect` makes keys of its own, and takes a comparer for them. That goes for the dictionaries of `Epiforge.Extensions.Collections` and for those of .NET: `Dictionary<TKey, TValue>`, `ConcurrentDictionary<TKey, TValue>`, and the sorted, immutable and frozen ones. Any other dictionary is treated as using default equality.

A dictionary query over a dictionary has its keys in the order in which they came, even if that dictionary is sorted. One made by `ObserveToDictionary` has them in the order of the list. For anything which needs an order, and for sums, counts and the like, go through a collection:

```csharp
using var observedPrices = collectionObserver.ObserveReadOnlyDictionary(prices);
using var pairs = observedPrices.ObserveToCollection((name, price) => new KeyValuePair<string, decimal>(name, price));
using var byName = pairs.ObserveOrderBy(pair => pair.Key);
using var total = pairs.ObserveSum(pair => pair.Value);
```

If several elements get the same key in `ObserveToDictionary`, the one which stands first in the list has it. The others are a fault in `OperationFault`, until they get other keys or that one leaves.

#### Enumerate Rather Than Index
Reach for `foreach` rather than the indexer. An enumeration goes from one element to the next, while most queries have to search for the element at a place, which takes longer the larger the collection is. Walking a filter which shows ten thousand elements took 265 microseconds by index and 77 with `foreach`, on one PC with .NET 10. What `foreach` costs instead is memory: it walks a copy, here of 160 KB, where the indexer allocates nothing.

#### Showing a Query on Another Thread
Where one thread changes a list and another shows it, give the other a copy of its own:

```csharp
IObservableCollectionQuery<Runner> all, shown;
lock (gate)
{
    all = collectionObserver.ObserveReadOnlyList(runners);
    shown = all.ObserveUsingSynchronizationContextEventually(screen);
}
```

Here another thread changes `runners`, each time under `gate`, and `screen` is the `SynchronizationContext` of the user interface. Each change is posted to that context and made to the copy there. The thread which makes the change doesn't wait for it.

* **The copy, and whatever you build over it, belongs to its context.** Use it only there.
* **Make the copy where the list is changed,** or under the lock which that takes, as above. Otherwise the copy can be wrong from then on, without a report.
* **Copy once, and last.** Filter, order and project first, and copy what comes out.
* **Dispose of the copy first,** in its context. Then dispose of the query below it where the list is changed:

```csharp
shown.Dispose();
lock (gate)
    all.Dispose();
```

**A copy holds up disposal.** A screen may still show an old object, so what the lambdas of a `CollectionObserver` made is disposed of only once the context of every copy made with that observer has run again, also of copies which never showed it. Copies whose context has stopped running hold it up until you dispose of them, and pile up changes meanwhile. So dispose of each copy you no longer need.

A copy which a lambda made is kept in the same way while another copy may still show it. Any other query a lambda made is disposed of at once, since it belongs where the list is changed. So if a screen is to show what a query in your lambda holds, let the lambda make a copy of it. Nothing may come after the copy there: write `query.ObserveIndividualChanges().ObserveUsingSynchronizationContextEventually(screen)`, not the other way around.

`ObserveUsingSynchronizationCallbackEventually` does the same with a callback of yours, which is called on a thread of the pool and decides when the changes may be made. If several changes wait, it's called once for all of them.

#### Patterns This Library Doesn't Support
These are the things we know we can't handle well, what you'd see, and what to do instead.

**Changes on one thread while another reads.** Results can be wrong from then on, without a report. See [One Thread Changes, or Many Read](#one-thread-changes-or-many-read).

**Changes nobody announces.** The library knows only what it's told. If a property changes without `PropertyChanged`, a query shows the new value whenever it next has a reason to read it, or never. Announce every change to what your expressions read.

**Changing a list from a handler of its own events.** An `ObservableCollection<T>` refuses that while anybody else listens to its `CollectionChanged`, and whatever observes the list does. See [When a Handler Makes Changes](#when-a-handler-makes-changes). A handler of the list's own `PropertyChanged` can change it, but runs before the list says what changed. Elements which are equal may then stand in another order in a query than in the list. Make such changes after the list has told of the first.

**A query of one observer over a query of another.** The results are right, but the two don't coordinate what they announce. Build related queries from one `CollectionObserver`.

#### Choosing a Library
Three other .NET libraries keep a derived collection correct as your data changes: [DynamicData](https://github.com/reactivemarbles/DynamicData), [NMF Expressions](https://github.com/NMFCode/NMF) and [ObservableComputations](https://github.com/IgorBuchelnikov/ObservableComputations). All four filter, sort, group, project and aggregate, and all four update the result when an element's property changes rather than only when the collection does. They are all good at what they set out to do, and they set out to do different things. Everything this section says one of them does, unless it says otherwise, is asserted by a test in `Epiforge.Extensions.Comparisons.Tests`, which exercises all four the same way, so a statement here that stops being true fails a test; what each offers beyond that is taken from its own documentation and public API.

**Start with what you already know.** If you know `INotifyPropertyChanged`, `ObservableCollection<T>` and LINQ, this library, NMF Expressions and ObservableComputations all ask you to learn little else: each reads what to watch out of an expression you write over the collection you already have. This library wants you to observe the collection first, NMF Expressions wants you to call `WithUpdates()` on it and to give the result a successor before it follows anything, and ObservableComputations wants you to bind each computation to an `OcConsumer` whose disposal tears it down. If you already know Rx, or you use ReactiveUI, DynamicData will feel like home — and it is probably already somewhere in your dependency graph.

| What you will actually run into | This library | DynamicData | NMF Expressions | ObservableComputations |
|---|---|---|---|---|
| Where your data lives | The `ObservableCollection<T>` you already have | A `SourceCache` or `SourceList`; adapting an existing collection is possible but much slower | The collection you already have, through `WithUpdates()` | The collection you already have |
| Saying which property to watch | Read out of your expression | You name it with `AutoRefresh` — forget it and your view goes quietly stale | Read out of your expression | Read out of your expression |
| An element announcing that all its properties changed, without naming one | Followed | Followed only when told to refresh on any property | Ignored | Ignored |
| A predicate or selector which throws while the view is built | The element is left out and the fault reported on the view; it returns once it stops throwing | The view ends | Building the view throws | Building the view throws |
| A change which makes it throw | Your setter returns, the fault is reported on the view, and the view recovers | The view ends, and your setter throws if nothing handles its error; `TransformSafe` catches a projection's | Your setter throws; the view recovers | Your setter throws; the view afterward misses elements added to the collection |
| A change on another thread while your handler is still handling the view's last change | Not allowed; your app has to see to it that one thread at a time makes changes | Waits until your handler returns | Applied to the view underneath your handler | Returns at once, and is applied once your handler returns |
| Values the view makes, when they are replaced or removed | Disposed of without being asked, if made with `new` or by a method marked for it | Disposed of when asked, with `DisposeMany` | Not reliably disposed of | Disposed of when asked, with `CollectionDisposing` |
| Combining collections | `ObserveConcat`, chained | Union, intersection, difference, and merging a changing set of sources | Concatenation, union, intersection, difference and joins | Concatenation, union, intersection, difference and zipping |
| Showing only what is on screen | A fixed slice that stays correct | Live paging and virtualization driven by a stream of requests | The first elements of an ordering, with `TopX` | Paging |
| Composing with anything else reactive | Through its change events | Everything in Rx composes with it | Through its change events | Through its change events |

When a view observes a single value rather than a collection, three of them observe an expression and differ in what they announce:

| An observed expression which | This library | NMF Expressions | ObservableComputations |
|---|---|---|---|
| reads one value twice, when that value changes | Announces the new result once | Announces a result the expression never had, then the new one | Announces the new result once |
| does not change when what it reads does | Announces nothing | Announces nothing | Announces its unchanged result |
| reads an element of a list by index | Follows the element there | Follows the element there | Does not follow it |
| catches an exception with `try` and `catch` | Observes the try | Refuses it | Observes the try |
| contains a query, such as a `Count` with a predicate | Refuses it; make a query such as `ObserveCount` in the expression instead | Follows it over a sequence given `WithUpdates()` | Follows its own operators, such as `Filtering(…).Count`, but not LINQ's |

**Use DynamicData if** you are already in Rx; you need to combine several collections by set operations; you need live paging, virtualization, size limits or expiry; you need asynchronous projections; you change your data from several threads at once; or you want the reassurance of a large and long-established user base.

**Use NMF Expressions if** you need what it offers beyond the others: transactions which apply several changes as one, a parallel execution engine, expressions which can be written back through, and incremental functions you can reuse.

**Use ObservableComputations if** you want its dispatching of computations to other threads, pausing, paging or zipping, and the code your views run never throws.

**Use this library if** you want a live view of a collection you already have with the least new vocabulary; or if the code your views run may throw and your application has to keep going.

**Where each is fastest and lightest,** in the measurements [below](#measured-against-other-libraries):
* **This library** builds every view fastest and with the least memory, and is fastest when an element enters or leaves a filter. It is also fastest at moving an element in an ordering, and when a change leaves a filter of ten thousand or more, or a grouping of a hundred thousand, as it is.
* **DynamicData** is fastest at moving an element between groups when there are a hundred thousand elements.
* **NMF Expressions** is second at moving an element in an ordering.
* **ObservableComputations** is fastest when a change leaves an ordering as it is, or a filter or a grouping of a thousand elements, and at moving an element between groups up to ten thousand elements. It allocates the least for a move between groups.

#### Measured Against Other Libraries
These are the times of three kinds of view in the four libraries, and the memory each allocates, on one PC (Intel Core Ultra 9 275HX, Windows 11) with .NET 10. The versions are DynamicData 9.5.0, NMF Expressions 2.3.0 and ObservableComputations 2.3.0. The benchmark is `ViewComparisonBenchmarks` in this repository. Each view goes by one property of its elements, and somebody listens to it, or to each of its 16 groups. Before anything was timed, each view was compared with what LINQ yields. DynamicData's views stand over a `SourceCache` which already holds the elements, since that is the form it leads with.

Each time is the geometric mean of the medians of three runs. The fastest is in bold, and so is another where the runs overlap. KB and MB are thousands and millions of bytes. The element itself allocates 48 B of each change, to announce it.

| Filtered | Elements | This library | DynamicData | NMF Expressions | ObservableComputations |
|---|---|---|---|---|---|
| A change which leaves the view as it is | 1,000 | 49.0 ns, 48 B | 171 ns, 434 B | 48.4 ns, 176 B | **28.7 ns**, 48 B |
|  | 10,000 | **51.0 ns**, 48 B | 227 ns, 437 B | 96.6 ns, 176 B | 54.3 ns, 48 B |
|  | 100,000 | **79.8 ns**, 48 B | 336 ns, 437 B | 162 ns, 176 B | 112 ns, 48 B |
| An element enters or leaves | 1,000 | **95.1 ns**, 120 B | 390 ns, 720 B | 288 ns, 872 B | 253 ns, 132 B |
|  | 10,000 | **99.7 ns**, 120 B | 1.46 μs, 720 B | 348 ns, 872 B | 2.57 μs, 132 B |
|  | 100,000 | **177 ns**, 120 B | 38.5 μs, 720 B | 593 ns, 872 B | 59.0 μs, 132 B |
| Building the view | 1,000 | **144 μs**, 315 KB | 481 μs, 2.17 MB | 829 μs, 3.01 MB | 352 μs, 1.07 MB |
|  | 10,000 | **3.59 ms**, 3.28 MB | 7.80 ms, 21.7 MB | 41.5 ms, 29.9 MB | 14.3 ms, 10.7 MB |
|  | 100,000 | **55.6 ms**, 32.0 MB | 358 ms, 214 MB | 593 ms, 298 MB | 186 ms, 106 MB |

| Sorted | Elements | This library | DynamicData | NMF Expressions | ObservableComputations |
|---|---|---|---|---|---|
| A change which leaves the view as it is | 1,000 | 72.5 ns, 48 B | 1.01 μs, 402 B | 47.4 ns, 176 B | **31.4 ns**, 48 B |
|  | 10,000 | 86.7 ns, 48 B | 9.62 μs, 393 B | 108 ns, 176 B | **58.9 ns**, 48 B |
|  | 100,000 | 166 ns, 48 B | 197 μs, 379 B | 144 ns, 176 B | **117 ns**, 48 B |
| An element goes elsewhere | 1,000 | **400 ns**, 120 B | 1.12 μs, 447 B | 427 ns, 732 B | 668 ns, 120 B |
|  | 10,000 | **504 ns**, 120 B | 10.6 μs, 448 B | 733 ns, 692 B | 9.97 μs, 120 B |
|  | 100,000 | **803 ns**, 120 B | 219 μs, 448 B | 998 ns, 674 B | 142 μs, 120 B |
| Building the view | 1,000 | **167 μs**, 363 KB | 578 μs, 2.19 MB | 592 μs, 2.18 MB | 682 μs, 1.12 MB |
|  | 10,000 | **3.56 ms**, 3.71 MB | 18.5 ms, 21.7 MB | 32.6 ms, 21.7 MB | 45.4 ms, 11.3 MB |
|  | 100,000 | **89.8 ms**, 36.5 MB | 368 ms, 214 MB | 548 ms, 216 MB | 7.82 s, 111 MB |

| Grouped | Elements | This library | DynamicData | NMF Expressions | ObservableComputations |
|---|---|---|---|---|---|
| A change which leaves the view as it is | 1,000 | 53.2 ns, 48 B | 532 ns, 2.06 KB | 47.5 ns, 176 B | **28.4 ns**, 48 B |
|  | 10,000 | **50.9 ns**, 48 B | 598 ns, 2.06 KB | 93.1 ns, 176 B | **52.8 ns**, 48 B |
|  | 100,000 | **86.6 ns**, 48 B | 910 ns, 2.06 KB | 181 ns, 176 B | 101 ns, 48 B |
| An element goes to another group | 1,000 | 578 ns, 257 B | 778 ns, 2.67 KB | 261 ns, 768 B | **219 ns**, 202 B |
|  | 10,000 | 728 ns, 248 B | 854 ns, 2.67 KB | 661 ns, 768 B | **460 ns**, 201 B |
|  | 100,000 | 1.85 μs, 248 B | **1.36 μs**, 2.67 KB | 9.87 μs, 768 B | 2.44 μs, 200 B |
| Building the view | 1,000 | **146 μs**, 363 KB | 708 μs, 2.46 MB | 979 μs, 2.77 MB | 411 μs, 1.16 MB |
|  | 10,000 | **3.74 ms**, 3.59 MB | 22.1 ms, 23.9 MB | 29.3 ms, 27.5 MB | 12.0 ms, 11.5 MB |
|  | 100,000 | **61.7 ms**, 34.7 MB | 371 ms, 234 MB | 471 ms, 273 MB | 159 ms, 114 MB |

ObservableComputations' ordering of a hundred thousand elements takes so long to build that only one build was timed in each of the three runs, which took 7.38 to 8.09 seconds. All other figures come from many repetitions.

**Building a view** is faster here than in the others, and takes less memory: it takes 2.2 to 5.2 times as long in the next fastest, and allocates 3.0 to 3.4 times as much in the next lightest. It still isn't free: a view of a hundred thousand elements took 56 to 90 ms and allocated 32 to 37 MB. Build one and keep it.

**A filter** is where changes go best here. An element which enters or leaves takes 2.7 to 3.5 times as long in the next fastest, which is ObservableComputations at a thousand elements and NMF Expressions from ten thousand on. In DynamicData and ObservableComputations it takes longer the more elements there are, 39 and 59 μs at a hundred thousand, where this library takes 0.2. A change which leaves a filter as it is takes less in ObservableComputations at a thousand elements, 29 ns instead of 49, and less here from ten thousand on.

**An ordering** moves an element fastest here. At a thousand elements that takes 1.1 times as long in NMF Expressions, the next fastest, at ten thousand 1.5 times, and at a hundred thousand 1.2 times. In DynamicData and ObservableComputations it takes 219 and 142 μs there, where this library takes 0.8. **A change which leaves the order as it is costs more here than in ObservableComputations,** 2.3 times as much at a thousand elements and 1.4 times at a hundred thousand. Beside NMF Expressions it costs 1.5 times as much at a thousand, 0.8 times at ten thousand, and 1.2 times as much at a hundred thousand.

**A grouping is this library's weak side.** At a thousand elements, moving one to another group takes 2.6 times as long as in ObservableComputations and 2.2 times as long as in NMF Expressions. At ten thousand it takes 1.6 times as long as in ObservableComputations, and at a hundred thousand 1.4 times as long as in DynamicData, which is fastest there.

These comparisons were written by someone who uses none of the other three, which is a real limitation on them. The harness and the tests are in this repository, the workloads are ordinary ones, and corrections are welcome.

### Ahead-of-Time Compilation
Observable expressions and queries work where the runtime cannot generate code, as under Native AOT and on iOS. This was checked under Native AOT on Windows on x64 and on macOS on Apple Silicon; in the iOS 26.5 simulator with .NET 10, where Mono compiles an app ahead of time; in the iOS 27.2 simulator with .NET 11; and in Mac Catalyst apps with both, all of them Release builds.

The package is marked as compatible with ahead-of-time compilation, and trimming and AOT analysis report nothing for it. An observation costs more there, because expressions are interpreted rather than compiled.

Two things differ:
* **An expression which uses a span faults.** `names.Contains(person.Name)` and `SequenceEqual` over arrays work, though C# 14 uses the methods for spans there. Others, such as `BitConverter.ToInt32(bytes)`, don't: C# calls the one for spans unless you say which you mean. If the elements are of a structure of your own, override `Equals(object)` as well as implementing `IEquatable<T>`, since the elements are compared by that there. Without it, `Contains` answers `false` for an element which is there, and nothing reports it.
* **`ExpressionEqualityComparer` takes two constants for different if their type is a structure which holds references or has gaps between its fields,** such as a tuple with a text in it.

---

## <img src="Epiforge.Extensions.Blazor/NuGet.png" width="64" height="64" alt="Blazor" style="float: left !important; padding-right: 0.5em !important;"> Blazor
[![Epiforge.Extensions.Blazor Nuget](https://img.shields.io/nuget/v/Epiforge.Extensions.Blazor.svg?logo=nuget) ![Downloads](https://img.shields.io/nuget/dt/epiforge.extensions.blazor)](https://www.nuget.org/packages/Epiforge.Extensions.Blazor)

### Reactive Components
This library re-renders Blazor components when the objects they read announce changes through `INotifyPropertyChanged` or `INotifyCollectionChanged`.
A component inherits from `ReactiveComponentBase` (or a layout from `ReactiveLayoutComponentBase`) and reads what it shows through `Observed`:

```razor
@inherits ReactiveComponentBase

@foreach (var line in ObservedCollection(() => Order.Lines))
{
    <tr>
        <td>@Observed(() => line.Product.Name)</td>
        <td>@Observed(() => line.Quantity)</td>
    </tr>
}
<p>Total: @Observed(() => Order.Total)</p>

@code {
    [Parameter]
    public Order Order { get; set; } = default!;
}
```

`Observed` returns the value its expression reads and remembers what it read.
When any object along the way announces a change to what was read from it, the component renders again.
`ObservedCollection` does the same and also watches the value it returns for changes to its contents.
Nothing has to be registered with dependency injection for either.

The API is modeled on [Phork.Blazor.Reactivity](https://github.com/phorks/phork-blazor-reactivity), so that moving from it is a matter of a namespace; see [Coming From Phork.Blazor.Reactivity](#coming-from-phorkblazorreactivity).

### What Can Be Observed
An expression passed to `Observed` is a chain of members, properties or fields, read from a constant: in practice a local the lambda captures, a loop variable, a pattern variable, or the component itself, as in `() => line.Product.Name` or `() => Order.Total`.
The closures the C# compiler generates to capture those locals are resolved rather than observed, and so are anonymous objects, so what an observation is is the object the chain starts from and the members it reads.
The same expression evaluated in two renders, through two different closures, over the same object is one observation; the same expression over two objects is two.

Every object along the chain which implements `INotifyPropertyChanged` is subscribed for the member read from it.
A change announced for that member's name, or with a null or empty name, which by convention means every property, re-renders the component; a change to anything else does not.
Each object is read only after it has been subscribed, so a change which lands between the subscription and the read cannot be missed.

Some expressions are refused with an `ArgumentException`: a method call, an indexer, an operator, a conversion such as boxing, or a chain starting from a static member.
So is a chain with a null partway along it, after the objects before the null have been subscribed, so that the component hears when the missing object arrives.
An empty nullable is no such null: its `HasValue` is `false`, and reading its `Value` throws `InvalidOperationException`.

### What Stays Observed
Only what the latest render used.
When a render ends, whatever the component observed and did not observe again during that render is released, which is what makes conditional markup safe: a branch no longer rendered stops being watched.
What a component observes outside a render, in `OnParametersSet` for instance, survives the end of the next render and is released at the end of the one after it unless it is observed again.
Disposing of the component releases everything.

### When Things Change
Objects may announce changes from any thread; components always render on their renderer's dispatcher.

A component told of several changes before it gets to render renders once.
Components of one renderer told of changes in the same turn of its dispatcher render together, in one batch, which on Blazor Server is one message to the browser and in a hybrid application one message to its web view, rather than one apiece.
When changes come from another thread while the dispatcher is idle, rendering waits one turn so that a burst of changes from that thread can be rendered together; this is a matter of timing on that thread and not a guarantee.
A component waiting to render for a change which renders anyway, because its parent rendered it, does not render a second time for that change.

### The Component Lifecycle
`ReactiveComponentBase` implements `IComponent`, `IHandleEvent` and `IHandleAfterRender` itself, with the lifecycle of `ComponentBase` on each version of .NET this library supports, rather than deriving from `ComponentBase`.
That is how it knows where each render begins and ends without reaching into the framework's internals: there is no reflection over private fields, no `Reflection.Emit` it cannot do without, and nothing to break when the framework changes how `ComponentBase` works inside.
Everything a component deriving from `ComponentBase` overrides or calls is there: `OnInitialized`, `OnParametersSet`, `OnAfterRender` and their asynchronous forms, `ShouldRender`, `StateHasChanged`, `InvokeAsync`, `SetParametersAsync`, `BuildRenderTree`, `DispatchExceptionAsync` from .NET 8, and `RendererInfo`, `Assets` and `AssignedRenderMode` from .NET 9.
Tests run the same scenarios against a component deriving from `ComponentBase` and one deriving from this class and require identical results, down to the order of lifecycle calls and the number of batches rendered.

**The cost is that these components are not `ComponentBase`.** Code which tests whether a component is a `ComponentBase`, or which only accepts one, will not recognize them.

A component which re-implements `IDisposable` with a `Dispose` method of its own must call the base class's, or it will keep observing after it has been removed; overriding the protected `Dispose(bool)` is the safer course.

A component which implements `IReactiveComponent` directly rather than inheriting from the base class can get an `IReactivityManager` from dependency injection after calling `AddEpiforgeBlazorReactivity` on its service collection; it must call the manager's `Initialize` with itself and the manager's `NotifyCycleEnded` at the end of each render.

### Bindings
`Binding(() => person.Name)` observes like `Observed` and returns an `IObservedBinding<T>` whose `Value` reads and writes the member at the end of the chain.
An overload takes a converter and a reverse converter, for binding to a value of a different type.
Writing a binding over a read-only member, or over an expression which reads no member at all, throws an `InvalidOperationException`.
`ConfigureBindings`, which a component may override, is called at the end of each render cycle, before what the cycle did not use is released.

### What It Costs
**Nothing is compiled per call and nothing is compiled per component.**
A chain of members is resolved into a path shared by every expression in the process which reads the same members, however many components and closures evaluate it, and each member is given one reader for the life of the process, generated where the runtime can generate code and made through reflection where it cannot.
What a component remembers about its observations is kept in small arrays which are searched rather than hashed until there are enough of them for hashing to pay.
Rendering a component again which observes what it observed last time allocates nothing in this library; where the runtime cannot generate code, reading a value of a value type through reflection boxes it, and that is all.

What a render does allocate is the expression tree the C# compiler builds for every call to `Observed`, a few hundred bytes each, which no library accepting an `Expression<Func<T>>` can avoid.

This library publishes under Native AOT without warnings of its own and works there, reading members through reflection rather than generating code; its tests also run with dynamic code disabled on .NET 8 and later.

### Measured Against Phork.Blazor.Reactivity
These are from the benchmarks in this repository, against Phork.Blazor.Reactivity 1.1.3, on one machine. KB are thousands of bytes. Each renders a table of 1,000 cells, 100 rows of 10, whose every cell observes three values: its bound value, that value's text, and its column's display type. Alongside the two libraries, the same table is rendered by cells deriving from `ComponentBase` which read the same values without observing anything, which is what Blazor itself costs, and by cells which also build the three expression trees the reactive cells pass, which is what the C# compiler costs whatever library receives them.

| | This library | Phork.Blazor.Reactivity | `ComponentBase`, observing nothing | `ComponentBase`, building the trees |
|---|---|---|---|---|
| Re-rendering every cell, each observing what it observed last time | **524.9 μs**, **984.1 KB** | 195,212.1 μs, 22,297.9 KB | 179.9 μs, 0.1 KB | 651.8 μs, 984.1 KB |
| Every row entering the table and leaving it again | **1,269.8 μs**, **2,725.6 KB** | 465,395.7 μs, 48,031.6 KB | 650.2 μs, 837.6 KB | 960.3 μs, 1,821.6 KB |
| Every cell's value changing in one turn of the dispatcher, each change announcing two properties a cell observes | **882.1 μs**, **1,016.6 KB**, in 1 batch | 267,581.1 μs, 44,770.7 KB, in 2,000 batches | 184.7 μs, 32.1 KB, re-rendering the table once, in 1 batch | |

**Most of what re-rendering costs is building the expression trees.** In these runs, this library took no more time to re-render the table than it took to render it and merely build the trees the cells pass, though the runs of the latter lay 14% apart. It allocates nothing beyond them; Phork takes 372x this library's time and 22.7x its allocation, because it compiles a lambda for every call to `Observed` on every render.

**Rows entering and leaving cost this library 904 KB per thousand cells above the trees**, which is what it remembers about three observations per cell and the subscriptions behind them, created and then released. Phork compiles delegates for every member of every chain in every new component, and takes 367x this library's time and 17.6x its allocation.

**When every value changes at once, this library renders each cell once, and all of them in one batch.** Phork renders a cell for each change announced, and outside an event handler each of those renders is a batch of its own: 2,000 batches for 1,000 cells, taking about 303x this library's time. In a hybrid application or on Blazor Server a batch is a message to the web view or the browser, which this measurement, made with a renderer that sends nothing, does not price.

### Coming From Phork.Blazor.Reactivity
Replace the `Phork.Blazor` namespace with `Epiforge.Extensions.Blazor`.
`AddPhorkBlazorReactivity()` becomes `AddEpiforgeBlazorReactivity()`, which is now needed only by components implementing `IReactiveComponent` directly.
`ReactiveComponentBase`, `ReactiveLayoutComponentBase`, `Observed`, `ObservedCollection`, both `Binding` overloads, `ConfigureBindings`, `IReactiveComponent`, `IReactivityManager` and `IObservedBinding<T>` keep their names and their meanings; `IObservedBinding<T>` moves out of a namespace of its own.

What behaves differently:

- **The components are not `ComponentBase`**, for the reason given in [The Component Lifecycle](#the-component-lifecycle).
- **A change announced with an empty property name re-renders**, as one with a null name always has; Phork ignores it.
- **Renders are coalesced.** Phork asks for a render for every change announced, and outside an event handler, where the renderer is not already gathering a batch, each request renders at once: an object announcing two properties a component reads renders it twice, and a thousand components changed together are rendered in a thousand batches. Here each component renders once per turn of the dispatcher and the components of one renderer share a batch. A render which Phork performed at once, inside the work which announced the change, now happens after that work finishes.
- **The reactivity manager is made by the component** rather than injected, and `IReactivityManager.Initialize` accepts any `IReactiveComponent` rather than only a `ComponentBase`. Phork attaches itself to the end of a `ComponentBase`'s render by replacing the framework's private render fragment through reflection; a component implementing `IReactiveComponent` here calls `NotifyCycleEnded` itself.
- **Each member along a chain is read once per call.** Phork reads the objects along the chain to subscribe to them and then reads the whole chain again for the value.
- **An exception thrown by a member read along a chain arrives as thrown**, where Phork wrapped one thrown before the last member in a `TargetInvocationException`.

---

## Platforms

### <img src="Epiforge.Extensions.Platforms.Windows/NuGet.png" width="64" height="64" alt="Platforms.Windows" style="float: left !important; padding-right: 0.5em !important;"> Windows
[![Epiforge.Extensions.Platforms.Windows Nuget](https://img.shields.io/nuget/v/Epiforge.Extensions.Platforms.Windows.svg?logo=nuget) ![Downloads](https://img.shields.io/nuget/dt/epiforge.extensions.platforms.windows)](https://www.nuget.org/packages/Epiforge.Extensions.Platforms.Windows)

This library includes utilities for interoperation with Microsoft Windows, including:

* `Activation` - provides information relating to Windows Activation
* `ConsoleAssist` - provides methods for interacting with consoles
* `Cursor` - wraps Win32 API methods dealing with the cursor
* `Shell` - wraps methods of the WScript.Shell COM object (specifically useful for invoking its `CreateShortcut` function)
* `Theme` - represents the current Windows theme (its `Color` and `IsDark` properties report what Windows says and are not settable)
* `User` - provides properties concerning the user, including `IdleTime`; `GetIdleTime` returns the same figure along with whether it is exact, which it is except when the session could not supply an absolute last-input timestamp and the system tick count has already wrapped
* `WindowingSystem` - provides methods for dealing with the windowing system, including reading and setting the foreground window, reading its position, and flashing windows

Also provides extension methods for dealing with processes, including:

* `CloseMainWindowAsync` - close the main window of the specified process
* `GetParentProcess` - gets the parent process of the specified process

---

# License
[Apache 2.0 License](LICENSE)

# Contributing
[Click here](CONTRIBUTING.md) to learn how to contribute.

# Acknowledgements
Makes use of the following excellent libraries:
* [AsyncEx](https://github.com/StephenCleary/AsyncEx) by Stephen Cleary
* [Ben.Demystifier](https://github.com/benaadams/Ben.Demystifier) by Ben Adams
* [PolySharp](https://github.com/Sergio0694/PolySharp) by Sergio Pedri

The API of the Blazor library is modeled on [Phork.Blazor.Reactivity](https://github.com/phorks/phork-blazor-reactivity) by Phorks, and its `ReactiveComponentBase` reproduces the lifecycle of `ComponentBase` from [ASP.NET Core](https://github.com/dotnet/aspnetcore); the notice ASP.NET Core carries is in [that library's README](Epiforge.Extensions.Blazor/README.md#acknowledgements).