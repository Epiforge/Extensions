namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents an observable collection which can be used to generate observable queries
/// </summary>
/// <remarks>
/// A query may tell of one change of its list in several steps, since an event of a collection describes one place alone: where an element joins <see cref="ObserveTake"/> at the start, another leaves it at the end. Whoever handles its events sees each step. A value made over the query, or an observed expression which reads it, changes once the last step is taken. Where one change reaches it by several paths, it may tell a state in between; the last one told is right.
/// <para>A handler may change what the query is made from. The query tells of that change once it has told all its handlers of the one under way. Another query, which isn't telling of anything, may tell of it before. If handlers answer each change with another without end, the chain is ended, and that is reported to <see cref="ICollectionObserver.UnhandledException"/> as <see cref="ObserverFaultKind.HandlerLoop"/>. The queries over that list may then be out of date: dispose of them all, and make them anew. Chains which go through a synchronization context or a synchronization callback aren't counted, since they let others have their turn. A chain which ends by itself is only taken for an endless one after far more rounds than an app has a use for. If each change is answered with more than one, what waits grows with each round, and the chain ends in running out of memory instead.</para>
/// <para>A lambda expression is followed through what it reads itself: properties, indexers, and the collections it calls a method on or gives to one. What a method or a delegate reads inside isn't seen. What can't be followed is refused with a <see cref="NotSupportedException"/> when the query is made: a lambda which isn't given to a query, a block, a loop or a switch, and an initializer of something to be disposed of.</para>
/// <para>The list itself may not be changed by a handler of its own <see cref="INotifyPropertyChanged.PropertyChanged"/>, which runs before the list says what changed: elements which are equal may then end up in another order here than there.</para>
/// </remarks>
public interface IObservableCollectionQuery<TElement> :
    IObservableQuery,
    IReadOnlyObservableRangeCollection<TElement>
{
    /// <summary>
    /// Gets what an expression of this query, or of a query it is made over, threw for an element, as the inner exception of an <see cref="EvaluationFaultException"/>, as long as it still would; an <see cref="AggregateException"/> if there are several
    /// </summary>
    Exception? OperationFault { get; }

    /// <summary>
    /// Continuously applies an accumulator function to each element of the collection
    /// </summary>
    /// <typeparam name="TAccumulate">The type of the accumulator value</typeparam>
    /// <typeparam name="TResult">The type of the resulting value</typeparam>
    /// <param name="seedFactory">A method to produce the initial accumulator value when the collection changes</param>
    /// <param name="func">An accumulator method to be invoked on each element</param>
    /// <param name="resultSelector">A method to transform the final accumulator value into the result value</param>
    /// <returns>The transformed final accumulator value</returns>
    /// <remarks>The three functions are delegates, so what they read can't be followed: the result is found anew from all elements when the collection changes, but not when a property of an element does</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TElement, TAccumulate> func, Func<TAccumulate, TResult> resultSelector);

    /// <summary>
    /// Continuously determines whether all elements of the collection satisfy a condition
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>true</c> when every element of the collection passes the test in the specified predicate, or if the collection is empty; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAll(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously determines whether the collection contains any elements
    /// </summary>
    /// <returns><c>true</c> if the collection contains any elements; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAny();

    /// <summary>
    /// Continuously determines whether any element of the collection satisfies a condition
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>true</c> if any elements in the collection pass the test in the specified predicate; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAny(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously appends an element to the end of the sequence
    /// </summary>
    /// <param name="element">The element to append</param>
    /// <returns>A new collection query that ends with <paramref name="element"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveAppend(TElement element);

    /// <summary>
    /// Continuously computes the average of the values in the collection
    /// </summary>
    /// <returns>The average value of the collection</returns>
    /// <remarks>The average is of the same type as the elements, so a collection of an integral type yields an integral average. Null values are passed over. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveAverage();

    /// <summary>
    /// Continuously computes the average of the values that are obtained by invoking a transform function on each element of the collection
    /// </summary>
    /// <typeparam name="TResult">The type of the values being averaged</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The average value of the collection</returns>
    /// <remarks>The average is of type <typeparamref name="TResult"/>, so select a fractional type if a fractional average is wanted. Null values are passed over. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TResult"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously casts the elements of the collection to the specified type
    /// </summary>
    /// <typeparam name="TResult">The type to cast the elements</typeparam>
    /// <returns>Each element of the collection cast to the specified type</returns>
    /// <remarks>
    /// An element which can't be cast is a fault, and the default of the type stands in its place.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveCast<TResult>();

    /// <summary>
    /// Continuously yields the elements of this collection and then those of another
    /// </summary>
    /// <param name="second">The other collection</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveConcat(IObservableCollectionQuery<TElement> second);

    /// <summary>
    /// Continuously determines the number of elements in the collection
    /// </summary>
    /// <returns>The number of elements in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<int> ObserveCount();

    /// <summary>
    /// Continuously determines the number of elements in the collection which satisfy a condition
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns>The number of elements in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<int> ObserveCount(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Observes the first of all elements which are equal
    /// </summary>
    /// <remarks>Elements are compared as they are when they join</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveDistinct();

    /// <summary>
    /// Observes the first of all elements which are equal
    /// </summary>
    /// <param name="comparer">What compares the elements</param>
    /// <remarks>Elements are compared as they are when they join</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveDistinct(IEqualityComparer<TElement> comparer);

    /// <summary>
    /// Continuously returns the element at a specified index in the collection
    /// </summary>
    /// <param name="index">The zero-based index of the element to retrieve</param>
    /// <returns>The element at the specified position in the collection</returns>
    /// <remarks>A negative index counts back from the end of the collection, so -1 is the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveElementAt(int index);

    /// <summary>
    /// Continuously returns the element at an index computed from the number of elements in the collection
    /// </summary>
    /// <param name="indexForCount">A function which is given the number of elements in the collection and returns the zero-based index of the element to retrieve</param>
    /// <returns>The element at the computed position in the collection</returns>
    /// <remarks>The index is computed afresh whenever the collection changes, in the same evaluation which reads the element, so the two never disagree about the count. <paramref name="indexForCount"/> is not called while the collection is empty, which faults as <see cref="ObserveFirst()"/> does; an index outside the collection is a fault, and so is a negative one, which isn't counted from the end as by <see cref="ObserveElementAt(int)"/>.</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveElementAt(Func<int, int> indexForCount);

    /// <summary>
    /// Continuously returns the element at a specified index in the collection or a default value if the index is out of range
    /// </summary>
    /// <param name="index">The zero-based index of the element to retrieve</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the index is outside the bounds of the collection; otherwise, the element at the specified position in the collection</returns>
    /// <remarks>A negative index counts back from the end of the collection, so -1 is the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveElementAtOrDefault(int index);

    /// <summary>
    /// Continuously returns the first element of the collection
    /// </summary>
    /// <returns>The first element in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveFirst();

    /// <summary>
    /// Continuously returns the first element in the collection that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns>The first element in the collection that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveFirst(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the first element of the collection, or a default value if the collection contains no elements
    /// </summary>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty; otherwise, the first element in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveFirstOrDefault();

    /// <summary>
    /// Continuously returns the first element of the collection that satisfies a condition or a default value if no such element is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty or if no element passes the test specified by <paramref name="predicate"/>; otherwise, the first element in the collection that passes the test specified by <paramref name="predicate"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveFirstOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Observes the elements grouped by key, as LINQ orders them: by the first element of each
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <remarks>A grouping stays the same object for as long as it has elements, and ends when its last one leaves. Equal ones are one query, so a handler on a grouping may go on being called after you disposed of yours, until the last of those who have an equal one does.</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Observes the elements grouped by key, as LINQ orders them: by the first element of each
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <param name="keyEqualityComparer">What compares the keys</param>
    /// <remarks>A grouping stays the same object for as long as it has elements, and ends when its last one leaves. Equal ones are one query, so a handler on a grouping may go on being called after you disposed of yours, until the last of those who have an equal one does.</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer);

    /// <summary>
    /// Creates a collection that is kept consistent with this collection, translating batch collection change notifications into individual element change notifications
    /// </summary>
    /// <returns>A collection kept consistent with this collection which raises collection change notifications only for individual element changes</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveIndividualChanges();

    /// <summary>
    /// Continuously returns the last element of the collection
    /// </summary>
    /// <returns>The value at the last position in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveLast();

    /// <summary>
    /// Continuously returns the last element of the collection that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns>The last element in the collection that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveLast(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the last element of the collection, or a default value if the collection contains no elements
    /// </summary>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty; otherwise, the last element in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveLastOrDefault();

    /// <summary>
    /// Continuously returns the last element of the collection that satisfies a condition or a default value if no such element is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty or if no elements pass the test in the predicate function; otherwise, the last element that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveLastOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the maximum value in the collection
    /// </summary>
    /// <returns>The maximum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TElement"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the maximum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMax();

    /// <summary>
    /// Continuously returns the maximum value in the collection according to a specified comparer
    /// </summary>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The maximum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the maximum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMax(IComparer<TElement> comparer);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the maximum value
    /// </summary>
    /// <typeparam name="TResult">The type of the maximum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The maximum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the maximum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TResult"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the maximum value according to a specified comparer
    /// </summary>
    /// <typeparam name="TResult">The type of the maximum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The maximum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the maximum is null. The comparer is given only the values the selector produced, and a value is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TResult"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the maximum key
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>The element with the maximum key</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>An element whose key is null is passed over, unless every key is null, where the first element is returned. Where more than one element has the maximum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the maximum key according to a specified comparer
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare keys</param>
    /// <returns>The element with the maximum key</returns>
    /// <remarks>An element whose key is null is passed over, its key never given to the comparer, unless every key is null, where the first element is returned. Where more than one element has the maximum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer);

    /// <summary>
    /// Continuously returns the minimum value in the collection
    /// </summary>
    /// <returns>The minimum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TElement"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the minimum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMin();

    /// <summary>
    /// Continuously returns the minimum value in the collection according to a specified comparer
    /// </summary>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The minimum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the minimum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMin(IComparer<TElement> comparer);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the minimum value
    /// </summary>
    /// <typeparam name="TResult">The type of the minimum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The minimum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the minimum is null. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TResult"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the minimum value according to a specified comparer
    /// </summary>
    /// <typeparam name="TResult">The type of the minimum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The minimum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the minimum is null. The comparer is given only the values the selector produced, and a value is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TResult"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the minimum key
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>The element with the minimum key</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>An element whose key is null is passed over, unless every key is null, where the first element is returned. Where more than one element has the minimum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the minimum key according to a specified comparer
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare keys</param>
    /// <returns>The element with the minimum key</returns>
    /// <remarks>An element whose key is null is passed over, its key never given to the comparer, unless every key is null, where the first element is returned. Where more than one element has the minimum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. A change of one element takes no more than about two comparisons for each time the number of elements can be halved. While the collection is empty, <see cref="IObservableScalarQuery{TResult}.Evaluation"/> has an <see cref="InvalidOperationException"/> as its fault, or just <c>null</c> if <typeparamref name="TElement"/> can be null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer);

    /// <summary>
    /// Continuously filters the elements of the collection based on a specified type
    /// </summary>
    /// <typeparam name="TResult">The type to filter the elements of the collection on</typeparam>
    /// <returns>A collection that contains elements from this collection of type <typeparamref name="TResult"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveOfType<TResult>();

    /// <summary>
    /// Continuously sorts the elements of the collection in ascending order according to a key
    /// </summary>
    /// <param name="selector">An expression to extract a key from an element; the key may be <c>null</c>, less than any other key</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector);

    /// <summary>
    /// Continuously sorts the elements of the collection in the specified order according to a key
    /// </summary>
    /// <param name="selector">An expression to extract a key from an element; the key may be <c>null</c>, less than any other key</param>
    /// <param name="isDescending"><c>true</c> to sort in descending order; otherwise, sort in ascending order</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector, bool isDescending);

    /// <summary>
    /// Continuously sorts the elements of the collection according to a series of key selectors and directions
    /// </summary>
    /// <param name="selectorsAndDirections">A series of key selectors and directions, the position of each determining its ordering priority; a key may be <c>null</c>, less than any other key</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveOrderBy(params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections);

    /// <summary>
    /// Continuously prepends an element to the beginning of the sequence
    /// </summary>
    /// <param name="element">The element to prepend</param>
    /// <returns>A new collection query that begins with <paramref name="element"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObservePrepend(TElement element);

    /// <summary>
    /// Continuously projects each element of the collection into a new form
    /// </summary>
    /// <typeparam name="TResult">The type of the value returned by <paramref name="selector"/></typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>A collection the elements of which are the result of invoking the transform function on each element of this collection</returns>
    /// <remarks>
    /// Where the function throws for an element that is a fault, and the default of the type stands in its place. A new object is told of though it equals the old one.
    /// Whoever asks for an equal projection gets the same objects, also from a method. An object of a class which the function makes with <c>new</c>, or what it gets from a query or from what is marked with <see cref="DisposeWhenDiscardedAttribute" />, is made for each, since each disposes of theirs or changes it on their own.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously projects each element of the collection to an <see cref="IEnumerable{TResult}"/> and flattens the resulting sequences into one collection
    /// </summary>
    /// <remarks>
    /// A sequence which announces its changes is followed. Any other is read again when something changes that <paramref name="selector"/> reads. An element for which the sequence is <c>null</c>, or for which <paramref name="selector"/> throws, has no elements here.
    /// </remarks>
    /// <typeparam name="TResult">The type of the elements of the sequences returned by <paramref name="selector"/></typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>A collection the elements of which are the result of invoking the one-to-many transform function on each element of this collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<TElement, IEnumerable<TResult>>> selector);

    /// <summary>
    /// Continuously returns the only element of the collection, and becomes faulted if there is not exactly one element in the collection
    /// </summary>
    /// <returns>The single element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSingle();

    /// <summary>
    /// Continuously returns the only element of the collection that satisfies a specified condition, and becomes faulted if there is not exactly one such element
    /// </summary>
    /// <param name="predicate">A function to test an element for a condition</param>
    /// <returns>The single element of the collection that satisfies a condition</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSingle(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the only element of the collection, or a default value if the collection is empty; becomes faulted if there is more than one element in the collection
    /// </summary>
    /// <returns>The single element of the collection, or <c>default</c>(<typeparamref name="TElement"/>) if the collection contains no elements</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveSingleOrDefault();

    /// <summary>
    /// Continuously returns the only element of the collection that satisfies a specified condition or a default value if no such element exists; becomes faulted if more than one element satisfies the condition
    /// </summary>
    /// <param name="predicate">A function to test an element for a condition</param>
    /// <returns>The single element of the collection that satisfies the condition, or <c>default</c>(<typeparamref name="TElement"/>) if no such element is found</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement?> ObserveSingleOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously bypasses a specified number of elements in the collection and then returns the remaining elements
    /// </summary>
    /// <param name="count">The number of elements to skip before returning the remaining elements</param>
    /// <returns>A collection that contains the elements that occur after the specified index in the input sequence</returns>
    /// <remarks>A negative <paramref name="count"/> counts back from the end of the collection, so -1 yields only the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveSkip(int count);

    /// <summary>
    /// Continuously returns the range of elements in the collection
    /// </summary>
    /// <param name="range">The range of elements to return</param>
    /// <returns>A collection that contains the range of elements that occur in the specified range</returns>
    /// <remarks><paramref name="range"/> is clamped to the bounds of the collection, which may change over the life of the query</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveSlice(Range range);

    /// <summary>
    /// Continuously computes the sum of the values in the collection
    /// </summary>
    /// <remarks>
    /// Whole numbers whose sum doesn't fit are a fault. Floating point is added up in <see cref="double"/> as a running total, which can drift by what rounding loses while elements come and go; with none left it is 0.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSum();

    /// <summary>
    /// Continuously computes the sum of the values that are obtained by invoking a transform function on each element of the collection
    /// </summary>
    /// <typeparam name="TResult">The type of the values being summed</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <remarks>
    /// <para>Whole numbers whose sum doesn't fit are a fault. Floating point is added up in <see cref="double"/> as a running total, which can drift by what rounding loses while elements come and go; with none left it is 0.</para>
    /// <para>Any structure which has <c>+</c> and <c>-</c> can be summed, starting from its default. That keeps a total of anything that can be taken back out of it, at the cost of one addition and one subtraction for each change.</para>
    /// </remarks>
    /// <example>
    /// An average in which some elements count for more than others:
    /// <code>
    /// readonly record struct Weighted(decimal Total, decimal Weight)
    /// {
    ///     public static Weighted operator +(Weighted x, Weighted y) =&gt;
    ///         new(x.Total + y.Total, x.Weight + y.Weight);
    ///
    ///     public static Weighted operator -(Weighted x, Weighted y) =&gt;
    ///         new(x.Total - y.Total, x.Weight - y.Weight);
    /// }
    ///
    /// var sum = items.ObserveSum(item =&gt; new Weighted(item.Price * item.Amount, item.Amount));
    /// var average = sum.ObserveTransform(sum =&gt; sum.Total / sum.Weight);
    /// </code>
    /// </example>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously returns a specified number of contiguous elements from the start of a sequence
    /// </summary>
    /// <param name="count">The number of elements to return</param>
    /// <returns>A collection that contains the specified number of elements from the start of the input sequence</returns>
    /// <remarks>A negative <paramref name="count"/> counts back from the end of the collection, so -1 yields all but the last element; a <paramref name="count"/> which exceeds the number of elements in the collection yields all of them</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveTake(int count);

    /// <summary>
    /// Observes the elements by their keys
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <remarks>Where several elements have the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull;

    /// <summary>
    /// Observes the elements by their keys
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <param name="equalityComparer">What compares the keys</param>
    /// <remarks>Where several elements have the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull;

    /// <summary>
    /// Observes a dictionary of what two functions yield for each element
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <param name="valueSelector">What yields the value of an element</param>
    /// <remarks>Where several elements have the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector)
        where TKey : notnull;

    /// <summary>
    /// Observes a dictionary of what two functions yield for each element
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <param name="valueSelector">What yields the value of an element</param>
    /// <param name="equalityComparer">What compares the keys</param>
    /// <remarks>Where several elements have the same key, the first has it and the others are a fault, until they get other keys or the first leaves</remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull;

    /// <summary>
    /// Observes the elements grouped by key, to be found by it
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <remarks>The grouping of any key can be asked for, also while no element has that key. Equal ones are one query, so a handler on a grouping may go on being called after you disposed of yours, until the last of those who have an equal one does.</remarks>
    [return: DisposeWhenDiscarded]
    IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull;

    /// <summary>
    /// Observes the elements grouped by key, to be found by it
    /// </summary>
    /// <param name="keySelector">What yields the key of an element</param>
    /// <param name="keyEqualityComparer">What compares the keys</param>
    /// <remarks>The grouping of any key can be asked for, also while no element has that key. Equal ones are one query, so a handler on a grouping may go on being called after you disposed of yours, until the last of those who have an equal one does.</remarks>
    [return: DisposeWhenDiscarded]
    IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
        where TKey : notnull;

    /// <summary>
    /// Continuously copies the collection, with each change made to the copy later by a thread of the pool, inside a callback
    /// </summary>
    /// <param name="context">An object which is passed to the callback</param>
    /// <param name="synchronizationCallback">Gets the copy and a method which makes the changes, to be called once the copy may be written to</param>
    /// <remarks>
    /// The callback may put the call off or leave it to another thread. If it throws, that is reported, and the changes wait for the next one which reaches the copy.
    /// The copy and what is over it belong to whoever the callback lets in, and may only be used there. For making and disposing of it, and for a callback which never makes the changes, all holds that is said of <see cref="ObserveUsingSynchronizationContextEventually"/>.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback);

    /// <summary>
    /// Continuously copies the collection, with each change made to the copy later in a synchronization context
    /// </summary>
    /// <param name="synchronizationContext">The context, to which the changes are posted</param>
    /// <remarks>
    /// <para>The copy and what is over it belong to the context, and may only be used there.</para>
    /// <para>Make the copy on the thread which changes the list, or under the lock which that takes for its changes. Otherwise making it may throw, or the copy may be wrong from then on without a word.</para>
    /// <para>The copy itself may be disposed of in its context or where the list is changed, also while the other side is at work. This query has to be held until then, and has to be disposed of where the list is changed, after the copy: if the copy is the last to hold it, a change under way may throw.</para>
    /// <para>If the context refuses a post, that is reported, and the changes wait for the next one which reaches the copy. A copy whose context never runs again piles up its changes, and holds up the disposal of the app's own objects which lambdas of the same observer made, until it is disposed of.</para>
    /// <para>Such an object is disposed of only once the context of each copy made with the observer has run past the moment it wasn't needed any more, on the thread which got there last. A copy which is disposed of isn't waited for. If disposing of it disposes of queries in turn, that has to be done where their list is changed.</para>
    /// <para>That goes for a copy which a lambda made, too. It hears nothing more once it isn't needed, and can be used as long as a copy above which the app made with the same observer may show it. Any other query a lambda made is disposed of at once, where the list is changed. If a copy still shows it, it can be read, but nothing can be made over it.</para>
    /// <para>The copy of a query of groupings shows the groupings themselves, which go on changing where the list does. To show what is in one elsewhere, copy that grouping, too.</para>
    /// <para>So copy last, also in a lambda, which may not make anything over a copy: <see cref="ObserveIndividualChanges"/> and the like go below it.</para>
    /// </remarks>
    /// <example>
    /// Another thread changes <c>runners</c>, each time under <c>gate</c>:
    /// <code>
    /// lock (gate)
    /// {
    ///     all = observer.ObserveReadOnlyList(runners);
    ///     shown = all.ObserveUsingSynchronizationContextEventually(screen);
    /// }
    /// </code>
    /// Once the screen no longer needs it, on the thread of the screen:
    /// <code>
    /// shown.Dispose();
    /// lock (gate)
    ///     all.Dispose();
    /// </code>
    /// </example>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext);

    /// <summary>
    /// Continuously filters the collection based on a predicate
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveWhere(Expression<Func<TElement, bool>> predicate);
}
