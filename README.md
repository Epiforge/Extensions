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
      - [Changes From Other Threads](#changes-from-other-threads)
      - [Fields Are Read Once](#fields-are-read-once)
      - [Optimizing Expressions](#optimizing-expressions)
      - [How an Expression Gets Observed](#how-an-expression-gets-observed)
    - [Observable Queries](#observable-queries)
      - [How Observable Queries Work and When to Use Them](#how-observable-queries-work-and-when-to-use-them)
      - [What a Query Announces](#what-a-query-announces)
      - [When a Query Faults](#when-a-query-faults)
      - [When Your Code Throws](#when-your-code-throws)
      - [Keys and Order](#keys-and-order)
      - [Enumerate Rather Than Index](#enumerate-rather-than-index)
      - [Observing Elements Directly](#observing-elements-directly)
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

* `ExpressionEqualityComparer` - Defines methods to support the comparison of expression trees for equality
* `ExpressionExtensions`, providing:
  * `Duplicate` - Duplicates the specified expression tree
  * `SubstituteMethods` - Recursively scans an expression tree to replace invocations of specific methods with replacement methods

### Observable Expressions
Upgrading from 8.0.0? [UPGRADING.md](https://github.com/Epiforge/Extensions/blob/main/UPGRADING.md) tells you what to look out for, beside the release notes.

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

While an expression is working out its new value it can pass through results that were never simultaneously true of its inputs; an addition whose two operands both derive from the same property has to compute one of them before the other. You are not told about those. A method your expression calls can also be called with such a result, so give it no side effects. Every event you receive carries a value the expression genuinely held, so a subscriber that redraws or broadcasts on one does that work once rather than twice, the second time only to correct the first.

Nor are you told anything at all when a change leaves the value where it found it. That is decided by a comparison, using the same equality the expression uses everywhere else, and it happens before `PropertyChanging` rather than after — so a handler for that event still reads the previous value, and a pair of events always means the value really moved.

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

An expression tree built at run time can also catch a fault with `Expression.TryCatch`, which C# will not write in a lambda. The body is evaluated first; while it faults, the first catch block whose type the fault is supplies the value instead, and that block is evaluated only then. A catch block whose body is `Expression.Rethrow` lets the fault through, so faults which should always spread can be listed ahead of one catching `Exception`. Catch blocks with a variable or a filter, and finally and fault blocks, are not supported.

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

Observable expressions also try to dispose of disposable objects they create in the course of their evaluation, when and where it makes sense. Use the `ExpressionObserverOptions` class for more direct control over this behavior.

A value the observer made and is to dispose of is disposed of once the observer has let go of it, and not while the thread which let go of it is in a handler of a change of a query or an observation. So such a handler can go on using a value it has just removed until it returns. A handler of anything else, such as a button's click, your collection's own `CollectionChanged`, `Disposed` or `UnhandledException`, can't. Disposal can also come later. Don't rely on this from another thread: if one thread can replace or remove a value while another uses it, guard the value yourself, or make the changes on one thread. One you keep from a query can be disposed of once another change replaces it. A view made by one of the `Eventually` methods can still show such a value until its own context has run.

Don't have the key selector of `ObserveToLookup` make an object which needs disposing, as the key or as part of it. The lookup can go on showing such a key after the observer has disposed of it. Numbers, strings and tuples of them are never affected.

#### What a Getter May Do
Reading a property should never change what a caller can see of an object. Loading or caching in a getter is fine, as long as nobody could tell. In `x => x.Rank + app.Prices.Total + app.Prices.LineCount`, suppose reading `LineCount` loads the prices, and `Total` shows 0 until something has. You can go on seeing that 0. Elsewhere, a condition can keep its old result, or a grouping can show an element in two groups.

Have `Total` load the prices too, or load them before you observe. If you can do neither, raise `PropertyChanged` for `Total` once the getter has returned, not from within it; the 0 shows until then. The same goes for a method your expression calls. 8.0.0 got some of these right, so check for them when you upgrade.

#### Changes From Other Threads
A source can change on any thread, including while an observation of it is being built or evaluated on another. As long as your sources do their part, which is told below, no change is lost: once the changes stop, every observation settles on what its expression gives over its sources as they then stand. You can dispose of an observation on any thread, too, even while another thread is evaluating it.

An observation is evaluated on the thread which raised the change, unless another thread is evaluating it at that moment, in which case that thread evaluates it again before it finishes and the thread which raised the change carries on without waiting. So the `PropertyChanged` which follows a change can arrive on a different thread from the change, and a setter can return before an observation reflects it.

Three things stay yours. While changes arrive on several threads at once, an observation can briefly report a value computed from reads taken at different moments, as any code reading shared state without a lock would, and it settles once they stop. And the observer reads your sources on whichever thread is evaluating, so a source must be safe to read while another thread changes it. `ObservableCollection<T>` is not: read in the middle of a change, it can throw, the observation reports that fault until the change's notification has it read again, and a `ConditionAsync` waiting on it completes with the fault.

The third is making a new value visible before announcing it. You can skip this if your objects change only on the thread which builds and evaluates your observations, or if you build observations and make changes under the same lock. You can also skip it if your setters use `SetBackedProperty` of `PropertyChangeNotifier` or `DynamicPropertyChangeNotifier`, which does it for you.

Otherwise, here is what can go wrong. A setter stores a value and then raises its event. An observation does the reverse: it subscribes to the event and then reads the value. When the two happen on different threads at the same instant, a processor may let the setter look for handlers before other threads can see the value it stored. The setter finds no handler, the observation reads the old value, and nothing tells either of them. The observation keeps the old value until the property next changes. This can happen as an observation is built, and as a change gives it something new to watch, such as an element added to a list. It's rare and throws nothing.

One line prevents it. In a setter of your own, put it between storing the value and raising the event:

```csharp
public string Name
{
    get => name;
    set
    {
        if (name == value)
            return;
        name = value;
        Interlocked.MemoryBarrier();
        OnPropertyChanged(nameof(Name));
    }
}
```

If a base class from another library stores the value and raises the event for you, as `ObservableObject` of the Community Toolkit does, override the method which raises it:

```csharp
protected override void OnPropertyChanged(PropertyChangedEventArgs e)
{
    Interlocked.MemoryBarrier();
    base.OnPropertyChanged(e);
}
```

This makes a value visible in time. It doesn't make a class safe to use from several threads, so it isn't enough for `ObservableCollection<T>`.

If you write the `add` and `remove` accessors of an event yourself, don't have them take a lock which your setters hold while they raise the event. An observer calls those accessors while it holds a lock of its own, and a change can make it want that same lock, so two threads can end up waiting for each other for good.

If nothing an observer's observations read changes while another thread builds, evaluates or disposes of one of them, as when all of it happens on a user interface thread, you can say so by setting `IsThreadSafe` to `false` in the options you hand the observer. It then evaluates without the interlocked operations the promises above cost: a raise against a thousand observations of one object costs 0.86x what it otherwise would, and a property change in a filtered view of a thousand about 0.8x. It is `true` by default, and setting it where changes do cross threads gives those promises up: a change can be lost, an observation can be evaluated before it is built, and observations disposed of on several threads at once can leave parts of themselves cached.

Queries keep the same promise once a `CollectionObserver` is observing what they are built over. When you ask a `CollectionObserver` to begin observing a sequence, whether an enumerable, a list or a dictionary, make sure nothing changes it until the call returns. From then on it can change on any thread, and a query built over it, or over another query, while it does misses none of those changes. So that what a query reads always matches what it has been told, observing a sequence which announces its changes keeps a copy of it, which costs 8 B per element, a reference to each, and, for a change far from the end of a long list, the time to move the rest of the copy: inserting and removing at the front of ten thousand elements costs 2.3 μs more, 1.6x what the list itself spends moving them. A list must announce its changes in the order it makes them, which one writer at a time ensures. A dictionary need not, because the observer reads each key a change names from the dictionary itself, so an `ObservableConcurrentDictionary<TKey, TValue>` can be changed by several threads at once. A dictionary's copy costs more for each key than a list's does for each element. The sequences an `ObserveSelectMany` selector returns which announce their changes are observed the same way from the moment the query first reads them, which is when it is built or when the selector first returns one, so one must not change while that happens. A second operand of `ObserveConcat` which is not a query of this library is observed the same way from the moment the concatenation is built, so it must not change while that happens. What `ObserveConcat`, `ObserveAppend`, `ObservePrepend`, `ObserveSkip`, `ObserveTake` and `ObserveSlice` return keeps no elements of its own, but reads those of the queries it is over as it is read. Its count and its elements are read separately, so copying one with `ToList` or `CopyTo`, or with LINQ, while another thread changes what it is over can throw, miss or repeat elements, or give you a copy which ends in empty places, even in its own handler. Copy it with a `foreach` loop over it instead.

A query's results change on whichever thread evaluated the change, so reading them on another thread while they change is a race of yours rather than the query's: enumerating, indexing or copying one can throw, miss or repeat elements, or give you a copy which ends in empty places. A handler of `ObserveConcat`, or of an append, prepend, skip or take over it, isn't safe from this, if another thread can change one of the sequences joined. To copy the query there, use a `foreach` over the query itself, not `ToList` or LINQ. To read a query on another thread, observe it through `ObserveUsingSyncRoot` and take the same lock while you read, or through `ObserveUsingSynchronizationContext` so that it changes on the thread which reads it. With `ObserveUsingSynchronizationCallback`, have the callback either run the change on the thread which reads the query, or take a lock which you also take while you read. The two forms ending in `Eventually` apply changes later, on another thread, so this matters even if your program uses only one: do the same for `ObserveUsingSynchronizationCallbackEventually`, and with `ObserveUsingSyncRootEventually`, take the lock while you read. Otherwise, a read can find the query empty for a moment.

A query runs your code while it holds locks of its own: your handlers, and the getters, selectors, comparers and accumulators it evaluates. So none of them may wait for another thread which may be using the query, changing or building over anything it is built over, or waiting for a lock your code holds. Sending work to a user interface thread and waiting for it does exactly that. If a handler or getter takes a lock of yours, every thread must take that lock before it changes or builds a query, never after. A handler of a group of `ObserveGroupBy` or `ObserveToLookup` must not wait on a thread which only reads the list of groups or the lookup, either. `ObserveUsingSynchronizationContext`, `ObserveUsingSyncRoot` and `ObserveUsingSynchronizationCallback` wait on their context, lock or callback only once those locks are released, so the thread they wait on can change what the query is built over while a change from another thread waits to be applied, and a change made within a handler of another query's announcements reaches them once that announcement is over. A query can be built over one synchronized with a context, eventually or not, on any thread.

Changes made without rest can pile up without limit in a query shown through a `SynchronizationContext`, where your handlers are slower than the changes and you use `ObserveUsingSynchronizationContextEventually`, or a thread takes another thread's context as its own. They can also pile up where a context's `Send` waits for something else and then runs the work on the calling thread, if only some of the threads making changes have that context as their current one.

Unless only one thread ever changes what your queries read, don't change it inside a handler: post the change and return, since a handler which changes what your queries read, while another thread is changing it too, can leave the two waiting for each other forever. Even with one thread, don't change it in a handler of a query's `PropertyChanging`: the query can be left holding the value or the fault it was about to take. Make the change in a handler of `PropertyChanged` instead. Don't build a query in a handler, either, over one which another thread may be changing: two threads which do this to each other can wait forever. Threads can also wait for each other forever with no handler of yours, while several of them change your collections, where a property your expressions read raises `PropertyChanged` from its own getter, or an object throws as its event is subscribed to. Raise the event once the getter has returned, and don't throw from `add`. If you set `Logger` in the options you hand the observer, threads which wait for each other this way are logged as critical, naming the threads and what each waits for, with the event `Epiforge_Extensions_Expressions_QueriesDeadlocked`; without it, nothing tells you. A freeze in which one of the threads waits for a lock of your own isn't logged, since the library can't see that lock.

Don't interrupt a thread (`Thread.Interrupt`) while it uses this library: changes can be lost, and locks can stay held. To stop work early, use a `CancellationToken`.

#### Fields Are Read Once
A field is read once: what it held when an observation first read it is what that observation goes on using. That's so for a captured local, a field of your own class, and a static field alike. When it is first read isn't promised: most are read as the observation is built, but one your expression reads only behind a condition can be read when the condition first lets it be. Assigning the field after that doesn't reach the observation. A query with `ObservesElementsDirectly` on may read it again, though, so don't count on either. Static properties behave the same way, so `e => e.Hired < DateTime.Now` compares against the moment it was created for as long as it lives.

```csharp
var threshold = low;
using var expr = observer.Observe(e => e.Salary > threshold.Amount, elizabeth);
threshold = high;    // expr is still comparing against low
low.Amount = 50000;  // expr re-evaluates
high.Amount = 90000; // expr does not
```

If you want the comparison to follow the value, do not assign the field — make the thing it points at a property of an object that notifies, and read that instead.

Dispose of a query before you assign a local or field it captured and make the same query again. While the first one stands, asking the same source for the same query gives you the first one back, still using what the field held when that query was made. If you need both at once, make them in a method which takes the value as a parameter, so that each captures a parameter of its own.

A method call is not kept that way. One which reads nothing that changes may still be made again each time your expression is evaluated. Where once is enough, make the call before you build the observation or the query, and capture what it returned.

What an observation holds of a structure is a copy. If a method changes the structure it is called on, calling it in your lambda may change the observation's copy and leave your field as it was, so keep such methods out of lambdas.

#### Optimizing Expressions
The `Optimizer` property of `ExpressionObserverOptions` specifies a method to invoke on each expression as an observation of it is created. The library observes what that method returns and can't check it, so it must always give the same value as your expression. Test it with your own expressions before you rely on it.

#### How an Expression Gets Observed
`Observe` takes a shortcut when it can and builds a graph when it cannot, deciding once when the observation is created. You receive the same values through the same events either way, as long as reading them changes nothing a caller can see; the shortcut is just faster and lighter.

The shortcut handles an expression built from these:

* the argument, constants, and captured locals
* fields, on anything above — including static fields
* static properties
* properties and indexers whose target is one of the above
* a property read through something which can change, such as `e => e.Name.Length` or `e => e.Manager.Rank`, which follows the value as it moves and re-subscribes where it lands
* `?:`, `&&`, `||` and `??`, whose deferred operands take their subscriptions the first time an evaluation reaches them, which is where the graph attaches its nodes for them
* a try built with `Expression.TryCatch`, whose catch blocks take their subscriptions the first time a fault selects them
* a call to the get method of a property or an indexer, which is how an indexer written in C# arrives, read as the member or index access it stands for
* object construction, object initializers and array initializers, including construction of a value the observer disposes of when nothing the constructor is given can change, made once and disposed once
* an invocation of a literal lambda, as a formula or rule engine building expression trees at run time commonly emits, reduced to the body it would have evaluated when each parameter is read exactly once and, unless its argument is a constant or the argument, not inside a deferred operand or a try, and otherwise bound as a let, which evaluates each argument once and before the body, as the graph does, unless its body subscribes to anything but the one argument it binds, or does so inside an operand it defers
* method calls and operators resolved to a method, unless the observer disposes of what one returned and what it is made on or given can change
* a property whose change notifications you have told the observer to ignore, treated as a static property is: read once and kept, and read again when what it is read through moves to another object, when it is read again being unspecified

What builds the graph instead: a let whose body subscribes to anything but the one argument it binds, or does so inside an operand it defers, because the graph rebuilds the body whenever an argument changes, detaching what the old body attached and attaching what the new one reaches; an indexer whose target can change; a member read on a value type which can notify; a call or operator whose return value the observer disposes of and whose target or arguments can change; a construction whose value the observer disposes of and whose arguments can change; a read of a property or an indexer you have registered for disposal, whatever it is read through, because the property can announce and the graph replaces and disposes of its value when it does; a read of an ignored property through a value type which can change; and an expression deferring more than 64 operands.

Where many observations are made of one lambda, as a query makes one for each element, a part of the expression which reads nothing of the argument and can change, such as a window computed from a clock against which every element is compared, is observed once for all of them, as the graph observes its node for that part once, and an observation is evaluated again only when that part's value changes by the equality of its type. It is taken when an evaluation first reaches it and kept for as long as an observation which reached it remains, its faults are thrown to exactly the observations reading it, and everything it causes happens inside the raise which changed it. What it reads through something which cannot announce is still pinned by each observation when that observation first reads it, so observations share it only where they pinned the same things. Which parts a lambda shares is written to the observer's logger at Debug level, under `EventIds.Epiforge_Extensions_Expressions_SubexpressionsShared`, when the lambda is first observed, so a test can confirm what is shared without counting reads.

Neither mechanism observes a lambda passed as an argument, such as the predicate handed to `Enumerable.Count`, or an array built from bounds, and asking to observe an expression containing either throws `NotSupportedException`.

Only the shortcut can observe an expression holding a value of a by-ref-like type, such as `ReadOnlySpan<T>`, and only where the platform allows dynamic code. Otherwise, observing it throws `NotSupportedException` or gives a fault. C# 14 can write such values into ordinary code: `BitConverter.ToInt32(bytes)`, given an array, calls the overload which takes a span. Calls over arrays such as `names.Contains(person.Name)` are observed either way. Under Native AOT, though, an array of a value type allows only `Contains` and `SequenceEqual`, and only where the type is a common one such as `int`, `Guid` or `DateTime`, rather than a nullable, a tuple, an enum or a structure of your own.

To find out about a particular expression, ask:

```csharp
var analysis = new DirectSubscriptionAnalyzer(options).Analyze(expression.Body);
// analysis.IsEligible says whether the shortcut handles it
// analysis.Ineligibility says why not, such as DirectSubscriptionIneligibility.ValueRequiresDisposal
// analysis.IneligibleExpression is the part responsible
```

Hand the analyzer the same options you hand the observer, since some of them decide what gets subscribed to at all. Set `UseObservationAcceleration` to `false` if you would rather always have the graph for single observations; it is `true` by default. While it's `false`, every query builds an observation of each element, whatever `ObservesElementsDirectly` says.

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

Bind a WPF or MAUI list control to `query.ObserveIndividualChanges()` rather than to the query. It announces one item at a time and keeps a copy of the elements for the control to read. A query by itself can announce several items at once, which WPF's list controls refuse, whatever they are bound to and in 8.0.0 as well, and a concatenation of two queries fed by one collection can show a control a change it hasn't announced yet.

Since queries subscribe to events for you, you need to call `Dispose` on them when you no longer need them.

```csharp
void Page_Unload(object? sender, EventArgs e)
{
    shownNotes.Dispose();
    orderedNotes.Dispose();
    observedNotes.Dispose();
}
```

Since the `ExpressionObserver` has a number of options governing its behavior, you may pass one you've made to the constructor of `CollectionObserver` to ensure those options are obeyed when observable expressions are created for your queries.

By default, the observer disposes of what your lambdas construct and what the static methods they call return, once it has let go of it. An object handed out more than once is recognized and disposed of once. A disposable structure can't always be. One which a method is given and hands back is disposed of once, but a structure has no identity of its own, so one which a method of yours keeps and hands out more than once is disposed of each time. Have such a method return a class, or set `DisposeStaticMethodReturnValues` to `false` in the options.

#### How Observable Queries Work and When to Use Them
It is worth being plain about what kind of thing this is, because "LINQ, but observable" undersells it and sets the wrong expectations.

A LINQ query is a description of a computation you run. Run it again and it does all of the work again. An Observable Query is not re-run. It is a small machine that holds the answer and repairs it, so when something changes, only the parts of the answer that depended on that thing are recomputed. The work is proportional to what changed rather than to how much data you have. If you want the name the literature uses for this idea, it is incremental, or self-adjusting, computation.

Three things that might otherwise look like arbitrary restrictions fall straight out of that:
1. Your selectors and predicates have to be expression trees rather than delegates because the machine has to read them to find out what they depend on. A delegate is opaque; there is nothing in it to subscribe to.
2. You have to dispose of a query because it is holding subscriptions to everything it depends on, and those subscriptions are the entire reason the answer stays right.
3. Faults reach you through `OperationFault` instead of being thrown, because the evaluation that failed happened later, on whichever thread evaluated the change. By then there is no call of yours left on the stack to throw out of.

What is not free is construction. Building the machine means reading every element, and usually building an observable expression for each, so it is proportional to the size of the collection. So build a query once and hold onto it. Do not build one per frame, per request, or per keystroke. The bargain is that you pay up front and then stop paying to read.

The same goes for the lambdas you hand it. The observer optimizes and analyzes a lambda once and remembers the result by the instance you gave it, and a lambda written inline is a new instance every time that line runs. Lambdas which differ only in the objects they captured are usually compiled once and share the result, but the rest is usually done again for each instance. So when you build queries over many collections, a query per row or per entity, keep each selector and predicate in a `static readonly` field and pass the same one every time. Over 256 one-element collections, with an `Optimizer` set, `ObserveWhere` given a held predicate took 220 μs, and given the same predicate written inline, 2,583 μs.

Reading is also cheaper than being told. A query subscribes to the one it is built on only while something is subscribed to it, and a filtered query works out where a change landed, and describes it, only when something will receive that description. So subscribe when you need to be told what changed, and simply read the query when you only need its answer to be right.

Which is also how to decide whether you want one. If you compute a result once and move on, plain LINQ is cheaper and simpler, and you should use it. If a result has to stay correct across a long run of small changes, such as a list someone is looking at, a running total, or a filter someone is typing into, that is what these are for.

#### What a Query Announces
A query announces each change as a collection or dictionary which changes in place does, and you can read it while it does. `Count` is announced as changing while it still reads what it was and as changed once it reads what the change leaves, before the notification describing the change, and not at all when a change leaves it as it was. When one change of a source takes several notifications to describe, each is delivered while the query is as that notification leaves it, so a handler reading the query finds what the notifications so far describe rather than what the whole change will leave. `ObserveGroupBy`, `ObserveToLookup` and `ObserveToCollection` are exceptions, and so is an `ObserveConcat` where one collection feeds both of the sequences it joins: from the first of several notifications, each is already as the whole change leaves it. Don't begin a copy of any of them, or start a tally from `Count`, in the middle of a change. Where no notification could be true wherever it applies, as when a flattening holds a changed inner sequence in more than one place or a move crosses the edge of a slice, the change is announced as a reset. Otherwise `ObserveSkip`, `ObserveTake` and `ObserveSlice` announce only what entered or left them, and nothing for a change outside them.

Where an element's property gets a new object equal to the one it had, a query may go on showing the old one. Don't dispose of the old object while a query can show it, or leave `Equals` as reference equality for types you dispose of.

A change whose source doesn't say where it happened is announced as a reset, since the query has to read the source again to find out. The exception is an `Add` with no index, which can be passed on without one, so have your own collections name the index.

When several things an element depends on change together, the element can appear for a moment, or leave and come back, or a projection can announce a result for it and then another, before the query settles. Don't count on hearing the fewest announcements possible.

Where one change reaches several observations or queries which don't depend on each other, the order they're notified in isn't specified, and needn't be the order you made them in. Each one's own announcements stay in sequence, unless a handler changes what it is being told about: see "Patterns This Library Doesn't Support".

#### When a Query Faults
The observable expressions a query builds are not yours to see, so their faults reach you through the query instead: every Observable Query has an `OperationFault` property.
Subscribe to its `PropertyChanging` and `PropertyChanged` events to be told when one of its observable expressions, or the query as a whole, runs into a problem.
If there is more than one fault in play, the value of `OperationFault` is an `AggregateException`.

A collection or dictionary of your own which announces a change a query can't read, such as one naming something of another type, gets the exception back, out of its own announcement. By then the query has read it again, so the query is right, unless that reading failed too, in which case it reads it once more at the next change. Handlers added to it after the query's own may not hear of the change, though. That includes those of another query over it, which can then be out of step.

A sum or an average of `decimal` which passes the range of its type shows a fault, and shows its value again once the elements fit. A sum of `int`, `long` or another integer type wraps instead, where LINQ's throws, and is right again once the elements fit. To be shown a fault there, sum as `decimal`. An average of `Int128`, `UInt128`, `Half`, `Complex`, `BigInteger` or a structure of your own can't be made. Building one over elements throws `InvalidCastException`. One built over an empty collection goes on showing the fault of having no elements, and reports the exception on `UnhandledException` as elements arrive, which ends the process if nothing handles it. Average as `double` or `decimal`.

Both keep a running total, so what a `double` or `float` rounds off stays lost, even after the element which caused it has gone, until the source is reset. Where that matters, use `decimal`. With two decimal places, it rounds only beside a value of about 7.9 × 10²⁶ or more.

#### When Your Code Throws
An expression which throws is a fault, as above. But the library calls other code of yours too: the handlers of its events, the `Dispose` of values it made, the `add` and `remove` accessors of events it listens to, and the context or callback you synchronize a query with. When one of those throws, the library catches the exception, finishes what it was doing, and calls the handlers still to come. Whoever changed the data doesn't hear of it. The observer reports it to you instead:

```csharp
var collectionObserver = new CollectionObserver();
collectionObserver.UnhandledException += (sender, e) =>
{
    logger.LogError(e.Exception, "{Kind}", e.Kind);
    e.Handled = true;
};
```

**A report which no handler marks as `Handled` is thrown on the thread pool, which ends your program.** So subscribe as you create the observer. A `CollectionObserver` reports for its queries, and an `ExpressionObserver` for the observations you make with it.

Comparisons are a little different. When a comparer, or an `Equals`, `GetHashCode` or `CompareTo` of yours, throws as a query takes a change, the query shows it as its fault, or the observer reports it, or both. When one throws as you build a grouping, a lookup or a dictionary, the build throws.

`Kind` says what threw, or what the library found:

* `ConsumerHandler`, `ValueDisposal`, `EventAccessor` and `ConsumerSynchronization` are the four above. After the last, the view can show the old result until the next change.
* `HandlerLoop` means handlers keep changing what they're being told about, 1,024 changes deep and counting. The changes go on. Only orderings, and queries which observe their elements directly, can tell you this; with any other, such a loop overflows the stack.
* `ConsumerComparison` means a comparer, or an `Equals`, `GetHashCode` or `CompareTo`, of yours threw.
* `LibraryDefect` means the library has a bug, unless your handlers change the dictionary they're being told about, or a comparison of yours threw earlier. If it's the library, please report it.
* `OwnerOutOfStep` means that a collection of yours announced a change it didn't make, such as one at the wrong index, or that the library has a bug. If it's the library, please report it.

Later releases may add kinds, so have your handler expect one it doesn't know.

#### Keys and Order
Dictionary queries adopt the key comparer of the dictionary they observe, so a query over a case-insensitive dictionary is itself case-insensitive, and so is every query built over it. They find the comparer through `Epiforge.Extensions.Collections.Generic.IHashKeys<TKey>`, or as the comparer of a `Dictionary<TKey, TValue>`, `ConcurrentDictionary<TKey, TValue>`, `ImmutableDictionary<TKey, TValue>` or, on .NET 8 and later, `FrozenDictionary<TKey, TValue>`. Over a `SortedDictionary<TKey, TValue>`, `SortedList<TKey, TValue>`, `ImmutableSortedDictionary<TKey, TValue>` or `ObservableSortedDictionary<TKey, TValue>`, keys its comparer orders alike are equal; that costs nothing when the comparer also determines equality, as every `StringComparer` does, and otherwise makes looking a key up take as long as the keys held. A projection given a comparer passes it on to the queries built over it. A dictionary which keeps its comparer to itself, such as a `ReadOnlyDictionary<TKey, TValue>` wrapped around one, is treated as using default equality.

A query over a sorted dictionary which uses its default ordering needs keys whose `CompareTo` and `Equals` agree. Where `CompareTo` ties two keys which `Equals` tells apart, the query can hold a pair the dictionary has removed or replaced.

`ObserveGroupBy`, `ObserveToLookup`, and `ObserveDistinct` do not order their results the way LINQ does.
Groupings are ordered by when they were created and the elements of a grouping by when they were added, rather than by where they occur in the source.
This is deliberate: holding a grouping at the position of its key's first occurrence would mean moving that grouping every time an element was inserted ahead of it, announcing a change to something whose membership did not change, which is the opposite of what an Observable Query is for.
Call `ObserveOrderBy` on the query, or on a grouping, when you want a defined order.

Among elements whose keys compare equal, `ObserveOrderBy` puts each one after those which were already there when it joined them, whether it was added or its key changed. An element whose key changes to one which compares equal to it stays where it is. Elements added together keep the order the source has them in, except that an object the source holds more than once is kept in one place. With equal keys, `a, b, a` becomes `a, a, b`. Where one change gives several elements the same key, the order they join in isn't specified.

What a reset of the source does to the order of elements whose keys are equal isn't promised. Give `ObserveOrderBy` a second key to decide between them yourself. With `ObserveGroupBy`, each grouping keeps its place on a reset, and its elements take the order the source then has them in.

#### Enumerate Rather Than Index
Reach for `foreach` rather than the indexer, because the difference between them is larger than it looks and grows with the collection.
An enumeration takes the query's lock once and then walks a list, while the indexer takes that lock again for every element you ask for; on a large collection it must also find each one in a tree, because a query keeps its elements' positions in one so that a change repairs only what it touched.
A query does remember the position it handed out last and searches outward from there, so asking for positions in order, or near one another, costs a fraction of asking for them at random, and what remains is mostly the repeated locking rather than the search.
Walking ten thousand elements by index instead of by enumerator measured 16x to 27x slower in order, and 74x to 128x out of order, depending on the query; at a hundred elements it was 9x to 14x in either order, and there the repeated locking is the whole of it.
Where you do need elements by position more than once, copy the query's contents and index the copy.

#### Observing Elements Directly
A query which filters, projects or orders a collection has to know when each element changes, and by default it builds an observation of each element to find out. Set `ObservesElementsDirectly` to `true` in the options you hand the observer, and `ObserveWhere`, `ObserveSelect` and `ObserveOrderBy` over a collection listen to the elements themselves instead, and evaluate your expression again for the one which changed. From version 10, queries will always work this way, and the option will be gone.

Observing elements directly is for large collections whose elements change little. What it costs is time on a common change: in our measurements, a change to an element which leaves the result as it was took 1.5x to 2.5x the time it takes with the option off, and 2.2x to 4.2x what it took in 8.0.0. What it saves is building and memory: a plain filter, projection or ordering of a thousand elements was built in 0.33x to 0.68x of the time, and it holds less. Over a handful of elements, such a query can hold more memory than it otherwise would. An app with many small queries and a few large ones can use two observers, one with `ObservesElementsDirectly` set, and start only the large queries from that one. A query keeps to the observer its source came from. To carry on from one observer to the other, hand the first one's query to the second's `ObserveReadOnlyList`.

Many expressions allow it, including those which follow a reference to another object, read a field, or share a part among the elements. A query which can't do it builds an observation of each element as it would have anyway, and writes a warning to the observer's `Logger` with the event ID `Epiforge_Extensions_Expressions_QueryNotObservingElementsDirectly`, saying why. The usual reasons are:

* the expression makes a value the observer must dispose of, from something which can change
* it uses an indexer on something which can change
* an ordering is of values rather than objects, or has more than 32 keys
* the elements are of a value type which implements `INotifyPropertyChanged`
* `UseObservationAcceleration` is `false`

Which queries can do it may change in any release, so watch for the warning rather than learning the list. Queries of dictionaries and the other operators build their observations as before, and write no warning. So does every query under an `IExpressionObserver` of your own.

What the option trades, at a thousand elements on .NET 10, against the same query building an observation of each. The first figure is the time beside the option off, so above 1x is slower. The bytes are what was allocated, with the option on against off:

| | Filter | Projection | Ordering |
|---|---|---|---|
| Building the query | 0.35x the time, 127,375 B against 554,345 B | 0.33x, 190,951 B against 638,897 B | 0.68x, 394,196 B against 736,838 B |
| Adding and removing an element | 0.76x, 368 B against 768 B | 0.73x, 456 B against 872 B | 0.85x, 464 B against 808 B |
| A change to an element | 1.02x, 120 B either way | 1.11x, 216 B either way | 0.97x, 216 B either way |
| A change to an element which leaves the result as it was | 1.49x, 48 B either way | 1.63x, 48 B either way | 2.33x, 72 B either way |
| A change to another object which a hundred of the elements refer to | 0.95x, 8,928 B against 7,248 B | 1.05x, 18,528 B against 16,848 B | 0.80x, 14,928 B against 13,247 B |
| A change to a value every element's expression reads | 0.99x, 72,072 B either way | 1.11x, 168,072 B either way | 0.85x, 148,224 B against 132,072 B |

Some queries gain less, or lose. Where the expression makes a value to be disposed of, building took 1.36x for a filter and 1.27x for an ordering, and a change took 1.38x for a filter and 1.45x for a projection. Over elements which are structures holding a reference, building took 0.78x for a filter and 0.73x for a projection, but a change took 1.24x and 1.25x.

Beside 8.0.0, the three queries in the table with the option on were built in 0.32x to 0.71x of the time, but adding and removing an element took 1.09x to 1.18x, and a change to one 1.31x to 1.42x.

Either way, the query holds the same results once changes stop. What differs is how it gets there:

* A handler which changes an element and reads the query at once can find its change missing from a query observing directly, where a filter or a projection building observations would have it. This is a limit, which orderings have either way. See the next section.
* When a result is replaced by an equal one, a projection building observations announces the replacement. One observing directly doesn't, as a rule. It may where the result can be disposed of or announces its own changes, or is a tuple or a structure which holds something of the kind.
* An element must raise its events with itself as the sender, or with none, for a query observing directly to hear them. That goes for `PropertyChanged`, and for `CollectionChanged` and `DictionaryChanged` where the element is itself a collection or a dictionary. A change which names some other object as the sender is not heard, and the query keeps its old result. A query building observations hears it either way. If your element wraps another object, have it raise the inner object's events as its own: `inner.PropertyChanged += (_, e) => PropertyChanged?.Invoke(this, e);`
* When one change causes another, the announcements can come in a different order.
* When something changes without announcing it, the two can hold different results, because they read it again at different times.
* When a handler changes the list it is being told about, either ends right, but may announce a reset in place of the separate changes. See the next section.

With `ObservesElementsDirectly`, a lambda which reads the same value both inside a branch and again outside it, such as `x => (x.IsOn ? x.Child.Value : 0) + x.Child.Value`, may not hear that value recover after its getter has thrown, even if `Child` announces it. The query stays at its fault until `x` announces a change of something the lambda reads, such as `Child`. Reading the value in one place avoids it.

An expression you build yourself with a `try` in it can show an old value instead, with no fault.

With `ObservesElementsDirectly`, an element whose getter throws while a lambda reads through it can stay faulted until the element itself announces a change. Announce one when the getter can be read again.

#### Patterns This Library Doesn't Support
These are the things we know we can't handle well, what you'd see, and what to do instead.

**A handler which changes the dictionary it is being told about.** Queries of that dictionary whose handlers come later hear the two changes in the wrong order, and can be wrong until the dictionary next resets. The library may also report a `LibraryDefect`, which ends your program if nothing handles it. Filters, projections and orderings of a list end right. They may announce a reset in place of the separate changes, though, and the order in which other handlers hear the two isn't promised. A handler which changes one of the lists a concatenation joins has a similar one: a copy you keep from its events can be left wrong. With `ObservesElementsDirectly` off, a handler of a query can do the same to a list. If it changes the list, or an element, the query's other handlers, and those of a filter or projection it is built over, can hear the second change before the first. A copy you keep from those events can then stay wrong, and so can a control bound to the query. What the queries themselves hold is right. Make the change after the announcement is over, by posting it to your context, for example.

**Changing a list from a handler of its own `PropertyChanged`.** Don't. Make the change once the first one has returned, for example by posting it to your dispatcher. If you do it in the handler, a query over the list puts items in the wrong places or holds the wrong ones, and stays wrong until the list is reset. That's because `ObservableCollection<T>` raises `PropertyChanged` for `Count` and `Item[]` before `CollectionChanged`, so it announces your handler's change before the one which caused it. A handler of `CollectionChanged` is no way out: the list throws `InvalidOperationException` when it is changed there while a query listens too.

**A handler which reads a query it has just changed.** If a handler changes an element or the source, the moment a query takes that change isn't promised. In this version, an ordering, a grouping or a lookup takes it only once every handler has been told of the one under way. With `ObservesElementsDirectly` on, so do filters, projections and what's built on them. Until then, your handler can read the old value or the old order, and sometimes so can another thread which has just changed an element. Take what the query holds from its events. Or post the work to your context, from a handler which runs on that context's own thread.

**Changes nobody announces.** The library knows only what it's told. If a property changes without `PropertyChanged`, a query shows the new value whenever it next has a reason to read it, or never. Announce every change to what your expressions read.

**A lambda which reads another query.** It can announce a result worked out before the other query caught up, and then the right one. Where you can, build the query being read first.

**A query of one observer over a query of another.** The results are right once changes stop, but the two don't coordinate what they announce. Build related queries from one `CollectionObserver`.

**A comparer, an `Equals`, a `GetHashCode` or a `CompareTo` which throws.** The query can be wrong afterward, often until its source resets. Have them return an answer for every value.

**What a later release may change.** This version does the following, but a later one may not, so don't build on it:

* reporting a chain of handlers' changes which doesn't end, rather than overflowing the stack
* logging threads which wait for each other
* noticing that a collection of yours announced a change it didn't make
* calling no handler on one thread once the observation it listens to was disposed of on another
* when a change made in a handler is taken, and in what order handlers hear it and the one under way
* when a value read only behind a condition is read, and how often a call which reads nothing that changes is made
* where a reset leaves elements whose keys are equal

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
| A change on another thread while your handler is still handling the view's last change | Waits until your handler returns; for a sorted view, it can return at once, and is applied once your handler returns (no test here covers a sorted view) | Waits until your handler returns | Applied to the view underneath your handler | Returns at once, and is applied once your handler returns |
| Values the view makes, when they are replaced or removed | Disposed of without being asked | Disposed of when asked, with `DisposeMany` | Not reliably disposed of | Disposed of when asked, with `CollectionDisposing` |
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
| contains a query, such as a `Count` with a predicate | Refuses it; use a query such as `ObserveCount` instead | Follows it over a sequence given `WithUpdates()` | Follows its own operators, such as `Filtering(…).Count`, but not LINQ's |

**Use DynamicData if** you are already in Rx; you need to combine several collections by set operations; you need live paging, virtualization, size limits or expiry; you need asynchronous projections; or you want the reassurance of a large and long-established user base.

**Use NMF Expressions if** moving elements in sorted views, or into and out of filtered ones, is where your time goes and the allocation it trades for that suits you, or if you need what it offers beyond the others: transactions which apply several changes as one, a parallel execution engine, expressions which can be written back through, and incremental functions you can reuse.

**Use ObservableComputations if** sorting views of about a thousand elements, moving elements between groups in a view of up to about ten thousand, or property changes which leave a filtered view of up to about ten thousand as it was, are where your time goes, and the code your views run never throws; or if you want its dispatching of computations to other threads, pausing, paging or zipping.

**Use this library if** you want a live view of a collection you already have with the least new vocabulary; if the code your views run may throw and your application has to keep going; if changes come from more than one thread; or if you care most about what a view allocates to build, or what a property change costs a filtered view of a hundred thousand elements or a grouped one of 65,536.

#### Measured Against Other Libraries
These are from the benchmarks in this repository, against DynamicData 9.5.0, NMF Expressions 2.3.0 and ObservableComputations 2.3.0, at a thousand elements unless stated otherwise, all on one machine and .NET 10, with `ObservesElementsDirectly` off, as it is by default. Each propagation figure is per property change, above what the same changes cost with nothing observing them at all. The best in each row is in bold, unless the measurements can't tell the best two apart. This library's filter raises its events only when something handles them, and the others' raise theirs regardless, so where an element moves into or out of it, it's compared with something handling them.

| | This library | DynamicData | NMF Expressions | ObservableComputations |
|---|---|---|---|---|
| A property change that does not alter a filtered view | **0 B**, 29.2 ns | 576 B, 183.1 ns | 129 B, 27.7 ns | **0 B**, **11.3 ns** |
| The same at ten thousand | **0 B**, 27.7 ns | 576 B, 199.8 ns | 128 B, 39.4 ns | **0 B**, **14.8 ns** |
| The same at a hundred thousand | **0 B**, **29.7 ns** | 576 B, 249.9 ns | 128 B, 334.3 ns | **0 B**, 86.2 ns |
| An element moving into or out of a filtered view | **72 B**, 172.1 ns, or 0 B and 127.7 ns with nothing handling its events | 672 B, 285.8 ns | 592 B, **131.6 ns** | 84 B, 581.9 ns |
| The same at ten thousand | **72 B**, 200.3 ns, or 0 B and 146.1 ns with nothing handling its events | 672 B, 534.3 ns | 592 B, **183.2 ns** | 84 B, 6,785.7 ns |
| Building a filtered view | **545 KB**, **252 μs** | 2,311 KB, 483 μs | 2,023 KB, 420 μs | 1,071 KB, 307 μs |
| An element moving in a sorted view | 150 B, 536.2 ns | 382 B, 981.7 ns | 556 B, 321.9 ns | **72 B**, **277.2 ns** |
| The same at ten thousand | 168 B, 720.1 ns | 400 B, 9,166.6 ns | 556 B, **348.4 ns** | **72 B**, 5,579.2 ns |
| An element moving to a random place in a sorted view | 168 B, 993.7 ns | 400 B, 1,141.7 ns | 603 B, **552.7 ns** | **72 B**, 629.5 ns |
| The same at ten thousand | 168 B, 1,688.9 ns | 400 B, 10,708.4 ns | 603 B, **1,068.0 ns** | **72 B**, 10,103.9 ns |
| Building a sorted view | **728 KB**, 309 μs | 2,134 KB, 487 μs | 1,857 KB, 400 μs | 1,094 KB, 329 μs |
| An element changing group | 168 B, 321.6 ns | 1,904 B, 619.1 ns | 640 B, 164.7 ns | **154 B**, **113.9 ns** |
| The same at ten thousand | 168 B, 406.3 ns | 1,904 B, 632.3 ns | 640 B, 596.3 ns | **153 B**, **303.2 ns** |
| The same at 65,536 | 168 B, **393.2 ns** | 1,904 B, 740.6 ns | 640 B, 10,998.5 ns | **153 B**, 1,277.2 ns |
| Building a grouped view | **562 KB**, **236 μs** | 2,313 KB, 539 μs | 2,118 KB, 472 μs | 1,118 KB, 375 μs |

**Filtering.** A property change which does not move an element in or out of a filtered view allocates nothing here, at a thousand, ten thousand and a hundred thousand elements alike: the predicate is re-evaluated in place and the view stays silent when the answer has not moved. ObservableComputations also allocates nothing for it, and is faster at a thousand elements and at ten thousand, taking 0.39x and 0.53x this library's time; at a hundred thousand it takes 2.90x this library's time. NMF Expressions takes 1.42x this library's time at ten thousand and 11.2x at a hundred thousand. When the change does move the element in or out of the view, NMF Expressions takes 131.6 ns and 592 B. This library takes 172.1 ns and 72 B a change with something handling the view's events, as a bound view has, and 127.7 ns and nothing without. DynamicData takes 285.8 ns and 672 B. ObservableComputations allocates 84 B for it, and takes 581.9 ns at a thousand elements and 6,785.7 ns at ten thousand, 11.7x the time for ten times the elements. DynamicData's model is a stream of change sets, so a refresh has to materialize one; neither is a defect.

**Sorting.** ObservableComputations moves an element in a sorted view of a thousand in 0.52x this library's time, allocating 72 B against 150 B, and NMF Expressions in 0.60x, allocating 556 B. ObservableComputations' cost grows fastest with the view, to 2.67x this library's time at four thousand and 7.75x at ten thousand. NMF Expressions' cost barely grows, and it takes 0.38x this library's time at four thousand and 0.48x at ten thousand, but it allocates 556 B a change and rebuilds its order whenever it is read: one walk of a sorted view of ten thousand allocates 371 KB there, against 78 KB here and next to nothing in either of the others. Even so, a view read after every thousand changes costs this library more: 1.61x NMF Expressions' time above the floor at a thousand elements, 2.19x at four thousand and 1.28x at ten thousand. When an element moves to a random place rather than a couple of places, NMF Expressions takes 0.56x this library's time among a thousand elements and 0.63x among ten thousand, ObservableComputations 0.63x and 5.98x, and DynamicData 1.15x and 6.34x. Building a sorted view of a thousand allocates 728 KB here and 1,094 KB in ObservableComputations, the next lowest.

**Grouping.** ObservableComputations moves an element between groups of a thousand in 0.35x and 0.36x this library's time in two benchmarks, allocating 154 B against 168 B, in 0.49x at four thousand and in 0.75x at ten thousand; at 65,536 it takes 3.25x this library's time, allocating 153 B to 198 B across the four sizes against this library's 168 B to 179 B. NMF Expressions takes 0.54x this library's time at a thousand, 0.74x at four thousand, 1.47x at ten thousand and 28.0x at 65,536. From a thousand elements to 65,536, this library's cost grows 1.25x, ObservableComputations' 11.3x, NMF Expressions' 65.3x and DynamicData's 1.19x.

**Against DynamicData, the size of the view moves the two rows differently.**

- **Sorting.** DynamicData's cost per move grows with the collection more than this library's does, so the gap widens with it: DynamicData takes 1.79x this library's time at a thousand elements, 5.13x at four thousand and 12.7x at ten thousand.
- **Grouping.** Neither grows much, and the two do not cross at any size measured: DynamicData takes 1.99x this library's time at a thousand elements, 1.56x at ten thousand and 1.88x at 65,536.

**The grouping cost depends on where in its group an element sits, and the benchmarks favor where they put it.** A grouping here keeps its elements in the order they were added, so moving one out of its old group means finding it first. It searches from both ends of the group at once, a comparison of references for each element passed, so an element which joined its group lately or long ago is found almost at once; the benchmarks move the same elements back and forth, so the element leaving a group is always one which joined it lately. One in the middle of a large group still costs a search of half of it. DynamicData's groups are keyed rather than positional, so a removal is a dictionary operation and costs the same wherever the element sits. If you need the elements of a group in a stable order, that search is what you are paying for. **A lookup built with `ObserveToLookup` is the same shape as a grouping here and behaves the same way.**

**What decides both is the size of the view the operator sees, not the size of your collection.** Filter ten thousand elements down to a thousand and then sort, and you are on the small-view side of every sorting comparison above.

**Against DynamicData, allocation does not cross.** At every size measured, this library allocates less for the same work: nothing at all for a change which leaves a filtered view as it was and 0.11x DynamicData's for one which moves an element into or out of it, 0.09x for grouping, and 0.39x to 0.42x for sorting. ObservableComputations allocates less than this library for sorting, and for grouping at a thousand, ten thousand and 65,536 elements but not at four thousand. To build a view, this library allocates the least of the four, whichever the view.

**As views grow.** Per property change above the floor, a filtered view here costs 29.2 ns at a thousand elements, 27.7 ns at ten thousand and 29.7 ns at a hundred thousand, against DynamicData's 183.1, 199.8 and 249.9 ns, which is 6.3x, 7.2x and 8.4x this library's time. The allocation figure is unchanged across all three sizes.

**Composition.** Ordering or grouping a filtered view costs each of this library and DynamicData about what ordering or grouping a view of the filtered size costs alone, or less. With ten thousand elements filtered to a thousand, and changes which leave the filter's result as it was, grouping on top of the filter costs this library 310.6 ns a change and DynamicData 502.3 ns, and ordering on top of it 524.8 ns and 859.5 ns; with the filter admitting five thousand, grouping costs 346.3 ns and 502.5 ns, and ordering 666.9 ns and 4,512.1 ns. So a chain does not change which one to prefer; only the size of the view arriving at each stage does.

Two more things worth knowing before you weigh any of the above.

**A live view is not free in any library.** Building a filtered view over ten thousand elements allocates 5.1 MB here, 10.6 MB in ObservableComputations, 19.6 MB in NMF Expressions and 22.9 MB in DynamicData, and over a hundred thousand 49.4 MB, 104.4 MB, 195.0 MB and 222.7 MB. What building a view allocates grows in proportion to the size of the collection in all four, and the time it takes grows faster: from a thousand elements to ten thousand, 21.2x here, 40.0x in ObservableComputations, 43.3x in DynamicData and 62.4x in NMF Expressions. What a view holds once built was not compared. Build one and keep it; none of them rewards building views casually.

**`ToObservableChangeSet()` over an existing `ObservableCollection<T>` costs DynamicData 164x what its own `SourceCache` does** for the same property changes. That is the path you land on if you adopt it without changing where your data lives, and it is worth knowing about before you do.

These comparisons were written by someone who uses none of the other three, which is a real limitation on them. The harness and the tests are in this repository, the workloads are ordinary ones, and corrections are welcome.

### Ahead-of-Time Compilation
Observable expressions and queries work where the runtime cannot generate code, as under Native AOT and on iOS. Both ways an expression gets observed work there, the shortcut and the graph, and they give the same values through the same events as they do with a JIT, with three limits. Most expressions holding a value of a by-ref-like type, such as `ReadOnlySpan<T>`, can't be observed there, as told above. Under Native AOT, unless your app keeps a structure's fields for reflection, and those of any structure in it, the library can take it for another of its type which holds something else. And a structure which isn't equal to itself, as one which holds a `NaN` and compares it with `==`, can be disposed of twice, or while it is still shown. This was checked under Native AOT on macOS on Apple Silicon and on Linux on x64, and in the iOS 26.5 simulator, where a .NET for iOS app is compiled ahead of time by Mono in Debug as well as in Release. Before 7.1.0, nearly every observation threw `PlatformNotSupportedException` in all of them. An app which turns on Mono's interpreter, as .NET MAUI does for Debug builds, can generate code by interpreting it, and it worked before 7.1.0 too.

The package is marked as compatible with ahead-of-time compilation, and trimming and AOT analysis report nothing for it, those limits included. Where it rebuilds a part of an expression you hand it, whatever that part needs from trimming or code generation, your own expression needed first.

Without code generation, an observation costs more, because the observer evaluates the expressions it would otherwise compile, reaching each property by reflection and each method without a generated method, and interprets any it cannot evaluate that way. `DirectSubscriptionAnalyzer` tells you whether an expression gets the shortcut or the graph. With a JIT, an observation takes none of these paths.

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
These are from the benchmarks in this repository, against Phork.Blazor.Reactivity 1.1.3, on one machine. Each renders a table of 1,000 cells, 100 rows of 10, whose every cell observes three values: its bound value, that value's text, and its column's display type. Alongside the two libraries, the same table is rendered by cells deriving from `ComponentBase` which read the same values without observing anything, which is what Blazor itself costs, and by cells which also build the three expression trees the reactive cells pass, which is what the C# compiler costs whatever library receives them.

| | This library | Phork.Blazor.Reactivity | `ComponentBase`, observing nothing | `ComponentBase`, building the trees |
|---|---|---|---|---|
| Re-rendering every cell, each observing what it observed last time | **602.4 μs**, **961.1 KB** | 179,647.6 μs, 21,775.3 KB | 173.1 μs, 0.1 KB | 505.9 μs, 961.1 KB |
| Every row entering the table and leaving it again | **1,363.8 μs**, **2,661.8 KB** | 466,764.7 μs, 47,015.1 KB | 694.9 μs, 818.0 KB | 1,019.1 μs, 1,779.0 KB |
| Every cell's value changing in one turn of the dispatcher, each change announcing two properties a cell observes | **990.0 μs**, **992.7 KB**, in 1 batch | 271,290.1 μs, 43,503.4 KB, in 2,000 batches | 203.0 μs, 31.4 KB, re-rendering the table once, in 1 batch | |

**Most of what re-rendering costs is building the expression trees.** This library re-renders the table in 1.19x the time it takes to render it and merely build the trees the cells pass, and allocates nothing beyond them; Phork takes 298x this library's time and 22.7x its allocation, because it compiles a lambda for every call to `Observed` on every render.

**Rows entering and leaving cost this library 883 KB per thousand cells above the trees**, which is what it remembers about three observations per cell and the subscriptions behind them, created and then released. Phork compiles delegates for every member of every chain in every new component, and takes 342x this library's time and 17.7x its allocation.

**When every value changes at once, this library renders each cell once, and all of them in one batch.** Phork renders a cell for each change announced, and outside an event handler each of those renders is a batch of its own: 2,000 batches for 1,000 cells, taking about 276x this library's time. In a hybrid application or on Blazor Server a batch is a message to the web view or the browser, which this measurement, made with a renderer that sends nothing, does not price.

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