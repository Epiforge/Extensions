namespace Epiforge.Extensions.Expressions.Observable.Query;

/// <summary>
/// Represents an observable collection which can be used to generate observable queries
/// </summary>
/// <typeparam name="TElement">The type of elements in the collection</typeparam>
public interface IObservableCollectionQuery<TElement> :
    IObservableQuery,
    IReadOnlyObservableRangeCollection<TElement>
{
    /// <summary>
    /// Gets the exception encountered while performing the operation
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
    /// <returns>><c>true</c> if the collection contains any elements; otherwise, <c>false</c></returns>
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
    /// <remarks>The average is of the same type as the elements, so a collection of an integral type yields an integral average</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveAverage();

    /// <summary>
    /// Continuously computes the average of the values that are obtained by invoking a transform function on each element of the collection
    /// </summary>
    /// <typeparam name="TResult">The type of the values being averaged</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The average value of the collection</returns>
    /// <remarks>The average is of type <typeparamref name="TResult"/>, so select a fractional type if a fractional average is wanted</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously casts the elements of the collection to the specified type
    /// </summary>
    /// <typeparam name="TResult">The type to cast the elements</typeparam>
    /// <returns>Each element of the collection cast to the specified type</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveCast<TResult>();

    /// <summary>
    /// Continuously concatenates a second collection to the collection
    /// </summary>
    /// <param name="second">The collection to concatenate to this collection</param>
    /// <returns>The concatenated elements of this and the specified collection</returns>
    /// <remarks>This query keeps no elements of its own, but reads those of its two sources as it is read; its count and its elements are read separately, so copying it with <see cref="Enumerable.ToList{TSource}(IEnumerable{TSource})"/> or <see cref="ICollection{T}.CopyTo(T[], int)"/>, or with LINQ, while another thread changes either source can throw, miss or repeat elements, or give a copy which ends in empty places, even in its own handler. Copy it with a <c>foreach</c> loop over it instead. Because its two sources may change independently of one another, this query holds a lock while raising its notifications so that the indices it reports stay consistent with its contents; changing one source from within a handler for one of those notifications, while another thread is changing that source, may therefore deadlock</remarks>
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
    /// Continuously returns distinct elements from the collection by using the default equality comparer to compare values
    /// </summary>
    /// <returns>The distinct elements from the collection</returns>
    /// <remarks>An element appears when its value first occurs and is withdrawn when its last occurrence is removed, so the elements are ordered by when they appeared, which does not necessarily match the order of the collection as <see cref="Enumerable.Distinct{TSource}(IEnumerable{TSource})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveDistinct();

    /// <summary>
    /// Continuously returns distinct elements from the collection by using a specified <see cref="IEqualityComparer{T}"/> to compare values
    /// </summary>
    /// <param name="comparer">An <see cref="IEqualityComparer{T}"/> to compare values</param>
    /// <returns>The distinct elements from the collection</returns>
    /// <remarks>An element appears when its value first occurs and is withdrawn when its last occurrence is removed, so the elements are ordered by when they appeared, which does not necessarily match the order of the collection as <see cref="Enumerable.Distinct{TSource}(IEnumerable{TSource})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveDistinct(IEqualityComparer<TElement> comparer);

    /// <summary>
    /// Continuously returns the element at a specified index in the collection
    /// </summary>
    /// <param name="index">The zero-based index of the element to retrieve</param>
    /// <returns>>The element at the specified position in the collection</returns>
    /// <remarks>A negative index counts back from the end of the collection, so -1 is the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveElementAt(int index);

    /// <summary>
    /// Continuously returns the element at an index computed from the number of elements in the collection
    /// </summary>
    /// <param name="indexForCount">A function which is given the number of elements in the collection and returns the zero-based index of the element to retrieve</param>
    /// <returns>The element at the computed position in the collection</returns>
    /// <remarks>The index is computed afresh whenever the collection changes, in the same evaluation which reads the element, so the two never disagree about the count. <paramref name="indexForCount"/> is not called while the collection is empty, which faults as <see cref="ObserveFirst()"/> does; an index outside the collection faults as <see cref="ObserveElementAt(int)"/> does. Queries are cached by the delegate given, so a caller wanting its observations shared passes the same delegate</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveElementAt(Func<int, int> indexForCount);

    /// <summary>
    /// Continuously returns the element at a specified index in the collection or a default value if the index is out of range
    /// </summary>
    /// <param name="index">The zero-based index of the element to retrieve</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the index is outside the bounds of the collection; otherwise, the element at the specified position in the collection</returns>
    /// <remarks>A negative index counts back from the end of the collection, so -1 is the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveElementAtOrDefault(int index);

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
    /// <returns>The first element in the collection that passes the test in the spredicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveFirst(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the first element of the collection, or a default value if the collection contains no elements
    /// </summary>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty; otherwise, the first element in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveFirstOrDefault();

    /// <summary>
    /// Continuously returns the first element of the collection that satisfies a condition or a default value if no such element is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty or if no element passes the test specified by <paramref name="predicate"/>; otherwise, the first element in the collection that passes the test specified by <paramref name="predicate"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveFirstOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Creates a collection that is kept consistent with this collection, translating batch collection change notifications into individual element change notifications
    /// </summary>
    /// <returns>A collection kept consistent with this collection which raises collection change notifications only for individual element changes</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveIndividualChanges();

    /// <summary>
    /// Continuously groups the elements of the collection according to a specified key selector function
    /// </summary>
    /// <typeparam name="TKey">The type of the key returned by <paramref name="keySelector"/></typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>A collection where each element is an <see cref="IObservableGrouping{TKey, TElement}"/> object which contains a sequence of objects and a key</returns>
    /// <remarks>A grouping is created when its key first occurs and discarded when its last element is removed, so groupings are ordered by creation and the elements of a grouping by addition, neither of which necessarily matches the order of the collection as <see cref="Enumerable.GroupBy{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Continuously groups the elements of the collection according to a specified key selector function
    /// </summary>
    /// <typeparam name="TKey">The type of the key returned by <paramref name="keySelector"/></typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="keyEqualityComparer">An <see cref="IEqualityComparer{T}"/> to compare keys</param>
    /// <returns>A collection where each element is an <see cref="IObservableGrouping{TKey, TElement}"/> object which contains a sequence of objects and a key</returns>
    /// <remarks>A grouping is created when its key first occurs and discarded when its last element is removed, so groupings are ordered by creation and the elements of a grouping by addition, neither of which necessarily matches the order of the collection as <see cref="Enumerable.GroupBy{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<IObservableGrouping<TKey, TElement>> ObserveGroupBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer);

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
    IObservableScalarQuery<TElement> ObserveLastOrDefault();

    /// <summary>
    /// Continuously returns the last element of the collection that satisfies a condition or a default value if no such element is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>default</c>(<typeparamref name="TElement"/>) if the collection is empty or if no elements pass the test in the predicate function; otherwise, the last element that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveLastOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously returns the maximum value in the collection
    /// </summary>
    /// <returns>The maximum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TElement"/>, or the type a nullable <typeparamref name="TElement"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the maximum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMax();

    /// <summary>
    /// Continuously returns the maximum value in the collection according to a specified comparer
    /// </summary>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The maximum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the maximum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMax(IComparer<TElement> comparer);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the maximum value
    /// </summary>
    /// <typeparam name="TResult">The type of the maximum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The maximum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/>, or the type a nullable <typeparamref name="TResult"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the maximum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the maximum value according to a specified comparer
    /// </summary>
    /// <typeparam name="TResult">The type of the maximum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The maximum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the maximum is null. The comparer is given only the values the selector produced, and a value is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the maximum key
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>The element with the maximum key</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/>, or the type a nullable <typeparamref name="TKey"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>An element whose key is null is passed over, unless every key is null, where the first element is returned. Where more than one element has the maximum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the maximum key according to a specified comparer
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare keys</param>
    /// <returns>The element with the maximum key</returns>
    /// <remarks>An element whose key is null is passed over, its key never given to the comparer, unless every key is null, where the first element is returned. Where more than one element has the maximum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMaxBy<TKey>(Expression<Func<TElement, TKey>> keySelector, IComparer<TKey> comparer);

    /// <summary>
    /// Continuously returns the minimum value in the collection
    /// </summary>
    /// <returns>The minimum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TElement"/>, or the type a nullable <typeparamref name="TElement"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the minimum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMin();

    /// <summary>
    /// Continuously returns the minimum value in the collection according to a specified comparer
    /// </summary>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The minimum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the minimum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMin(IComparer<TElement> comparer);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the minimum value
    /// </summary>
    /// <typeparam name="TResult">The type of the minimum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The minimum value in the collection</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/>, or the type a nullable <typeparamref name="TResult"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over, unless there are no others, where the minimum is null. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously invokes a transform function on each element of the collection and returns the minimum value according to a specified comparer
    /// </summary>
    /// <typeparam name="TResult">The type of the minimum value</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare values</param>
    /// <returns>The minimum value in the collection</returns>
    /// <remarks>Null values are passed over, and never given to the comparer, unless there are no others, where the minimum is null. The comparer is given only the values the selector produced, and a value is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TElement, TResult>> selector, IComparer<TResult> comparer);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the minimum key
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>The element with the minimum key</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/>, or the type a nullable <typeparamref name="TKey"/> holds, is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>An element whose key is null is passed over, unless every key is null, where the first element is returned. Where more than one element has the minimum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveMinBy<TKey>(Expression<Func<TElement, TKey>> keySelector);

    /// <summary>
    /// Continuously returns the element of the collection for which a key selector returns the minimum key according to a specified comparer
    /// </summary>
    /// <typeparam name="TKey">The type of the key</typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="comparer">An <see cref="IComparer{T}"/> to compare keys</param>
    /// <returns>The element with the minimum key</returns>
    /// <remarks>An element whose key is null is passed over, its key never given to the comparer, unless every key is null, where the first element is returned. Where more than one element has the minimum key and it is not null, which of them is returned is not specified; a caller which needs one in particular supplies a comparer which breaks the tie. The comparer is given only the keys the selector produced, and a key is re-read only when something the selector reads announces a change, so a comparer which consults anything else is not told when that changes. Each change to the collection costs a number of comparisons logarithmic in the number of distinct values, whether or not it disturbs the result, and constructing the query costs as many for each element; the query holds each distinct value once</remarks>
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
    /// <param name="selector">An expression to extract a key from an element</param>
    /// <returns>A collection whose elements are sorted according to the key selector</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector);

    /// <summary>
    /// Continuously sorts the elements of the collection in the specified order according to a key
    /// </summary>
    /// <param name="selector">An expression to extract a key from an element</param>
    /// <param name="isDescending"><c>true</c> to sort in descending order; otherwise, sort in ascending order</param>
    /// <returns>A collection whose elements are sorted according to the key selector in descending order</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveOrderBy(Expression<Func<TElement, IComparable>> selector, bool isDescending);

    /// <summary>
    /// Continuously sorts the elements of the collection according to a series of key selectors and directions
    /// </summary>
    /// <param name="selectorsAndDirections">A series of key selectors and directions, the position of each determining its ordering priority</param>
    /// <returns>A collection whose elements are sorted according to key selectors and directions</returns>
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
    /// Continuously counts the elements of the collection which sort ahead of an element and those which sort level with it, according to a key
    /// </summary>
    /// <param name="element">The element to rank</param>
    /// <param name="selector">An expression to extract a key from an element</param>
    /// <param name="isDescending"><c>true</c> to rank in descending order; otherwise, rank in ascending order</param>
    /// <returns>The number of elements whose keys sort strictly ahead of the element's, and the number whose keys sort level with it, which includes the element itself</returns>
    /// <remarks>An element occurring more than once is counted once for each occurrence. A rank which shares places among ties is one more than the number ahead; one which averages them is the number ahead plus half of one more than the number level. The ordering is the one <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}}, bool)"/> maintains for the same key and direction, and is shared with it. The rank faults while the element is not in the collection</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, Expression<Func<TElement, IComparable>> selector, bool isDescending);

    /// <summary>
    /// Continuously counts the elements of the collection which sort ahead of an element and those which sort level with it, according to a series of key selectors and directions
    /// </summary>
    /// <param name="element">The element to rank</param>
    /// <param name="selectorsAndDirections">A series of key selectors and directions, the position of each determining its ordering priority</param>
    /// <returns>The number of elements which sort strictly ahead of the element, and the number which sort level with it on every key, which includes the element itself</returns>
    /// <remarks>An element occurring more than once is counted once for each occurrence. The ordering is the one <see cref="ObserveOrderBy(ValueTuple{Expression{Func{TElement, IComparable}}, bool}[])"/> maintains for the same selectors and directions, and is shared with it. The rank faults while the element is not in the collection</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<(int Ahead, int Tied)> ObserveRank(TElement element, params (Expression<Func<TElement, IComparable>> selector, bool isDescending)[] selectorsAndDirections);

    /// <summary>
    /// Continuously projects each element of the collection into a new form
    /// </summary>
    /// <typeparam name="TResult">The type of the value returned by <paramref name="selector"/></typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>A collection the elements of which are the result of invoking the transform function on each element of this collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveSelect<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously projects each element of the collection to an <see cref="IEnumerable{TResult}"/> and flattens the resulting sequences into one collection
    /// </summary>
    /// <typeparam name="TResult">The type of the value returned by <paramref name="selector"/></typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>An colelction the elements of which are the result of invoking the one-to-many transform function on each element of this collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TResult> ObserveSelectMany<TResult>(Expression<Func<TElement, IEnumerable<TResult>>> selector);

    /// <summary>
    /// Continuously returns the only element of the collection, and becomes faulted if there is not exactly one element in the collection
    /// </summary>
    /// <returns>The single element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSingle();

    /// <summary>
    /// Continuously returns the only element of the collection that satisfies a specified condition, and becomes faulted if more than one such element exists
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
    IObservableScalarQuery<TElement> ObserveSingleOrDefault();

    /// <summary>
    /// Continuously returns the only element of the collection that satisfies a specified condition or a default value if no such element exists; becomes faulted if more than one element satisfies the condition
    /// </summary>
    /// <param name="predicate">A function to test an element for a condition</param>
    /// <returns>The single element of the collection that satisfies the condition, or <c>default</c>(<typeparamref name="TElement"/>) if no such element is found</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSingleOrDefault(Expression<Func<TElement, bool>> predicate);

    /// <summary>
    /// Continuously bypasses a specified number of elements in the collection and then returns the remaining elements
    /// </summary>
    /// <param name="count">The number of elements to skip before returning the remaining elements</param>
    /// <returns>An collection that contains the elements that occur after the specified index in the input sequence</returns>
    /// <remarks>A negative <paramref name="count"/> counts back from the end of the collection, so -1 yields only the last element</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveSkip(int count);

    /// <summary>
    /// Continuously returns the range of elements in the collection 
    /// </summary>
    /// <param name="range">The range of elements to return</param>
    /// <returns>An collection that contains the range of elements that occur in the specified range</returns>
    /// <remarks><paramref name="range"/> is clamped to the bounds of the collection, which may change over the life of the query</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveSlice(Range range);

    /// <summary>
    /// Continuously computes the sum of the values in the collection
    /// </summary>
    /// <returns>The sum of the values in the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TElement> ObserveSum();

    /// <summary>
    /// Continuously computes the sum of the values that are obtained by invoking a transform function on each element of the collection
    /// </summary>
    /// <typeparam name="TResult">The type of the values being summed</typeparam>
    /// <param name="selector">A transform function to apply to each element</param>
    /// <returns>The sum of the projected values</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TElement, TResult>> selector);

    /// <summary>
    /// Continuously returns a specified number of contiguous elements from the start of a sequence
    /// </summary>
    /// <param name="count">The number of elements to return</param>
    /// <returns>An collection that contains the specified number of elements from the start of the input sequence</returns>
    /// <remarks>A negative <paramref name="count"/> counts back from the end of the collection, so -1 yields all but the last element; a <paramref name="count"/> which exceeds the number of elements in the collection yields all of them</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveTake(int count);

    /// <summary>
    /// Creates a dictionary which continuously projects each element of the collection into a key/value pair
    /// </summary>
    /// <typeparam name="TKey">The type of the keys in the <see cref="IObservableDictionaryQuery{TKey, TElement}"/></typeparam>
    /// <param name="keySelector">A transform function to apply to each element to produce a key for it</param>
    /// <returns>A dictionary the key/value pairs of which are the result of invoking the transform function on each element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull;

    /// <summary>
    /// Creates a dictionary which continuously projects each element of the collection into a key/value pair
    /// </summary>
    /// <typeparam name="TKey">The type of the keys in the <see cref="IObservableDictionaryQuery{TKey, TElement}"/></typeparam>
    /// <param name="keySelector">A transform function to apply to each element to produce a key for it</param>
    /// <param name="equalityComparer">The equality comparer to use to compare keys in the dictionary</param>
    /// <returns>A dictionary the key/value pairs of which are the result of invoking the transform function on each element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TElement> ObserveToDictionary<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull;

    /// <summary>
    /// Creates a dictionary which continuously projects each element of the collection into a key/value pair
    /// </summary>
    /// <typeparam name="TKey">The type of the keys in the <see cref="IObservableDictionaryQuery{TKey, TValue}"/></typeparam>
    /// <typeparam name="TValue">The type of the values in the <see cref="IObservableDictionaryQuery{TKey, TValue}"/></typeparam>
    /// <param name="keySelector">A transform function to apply to each element to produce a key for it</param>
    /// <param name="valueSelector">A transform function to apply to each element to produce a value for it</param>
    /// <returns>A dictionary the key/value pairs of which are the result of invoking the transform functions on each element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector)
        where TKey : notnull;

    /// <summary>
    /// Creates a dictionary which continuously projects each element of the collection into a key/value pair
    /// </summary>
    /// <typeparam name="TKey">The type of the keys in the <see cref="IObservableDictionaryQuery{TKey, TValue}"/></typeparam>
    /// <typeparam name="TValue">The type of the values in the <see cref="IObservableDictionaryQuery{TKey, TValue}"/></typeparam>
    /// <param name="keySelector">A transform function to apply to each element to produce a key for it</param>
    /// <param name="valueSelector">A transform function to apply to each element to produce a value for it</param>
    /// <param name="equalityComparer">The equality comparer to use to compare keys in the dictionary</param>
    /// <returns>A dictionary the key/value pairs of which are the result of invoking the transform functions on each element of the collection</returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveToDictionary<TKey, TValue>(Expression<Func<TElement, TKey>> keySelector, Expression<Func<TElement, TValue>> valueSelector, IEqualityComparer<TKey> equalityComparer)
        where TKey : notnull;

    /// <summary>
    /// Creates a collection of keys each continuously mapped to one or more values
    /// </summary>
    /// <typeparam name="TKey">The type of the key returned by <paramref name="keySelector"/></typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <returns>A dictionary where each value is an <see cref="IObservableGrouping{TKey, TElement}"/> object which contains a sequence of objects and a key</returns>
    /// <remarks>Groupings are retained once created, including for a key which is requested but not present, so a grouping may be empty; groupings are ordered by creation and the elements of a grouping by addition, neither of which necessarily matches the order of the collection as <see cref="Enumerable.ToLookup{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required. An element whose key is <c>null</c> is left out of the lookup and reported by <see cref="OperationFault"/> in an <see cref="EvaluationFaultException"/> naming the element, as one whose key selector faults is, until its key is no longer <c>null</c> or it leaves the collection</remarks>
    [return: DisposeWhenDiscarded]
    IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector)
        where TKey : notnull;

    /// <summary>
    /// Creates a collection of keys each continuously mapped to one or more values
    /// </summary>
    /// <typeparam name="TKey">The type of the key returned by <paramref name="keySelector"/></typeparam>
    /// <param name="keySelector">A function to extract the key for each element</param>
    /// <param name="keyEqualityComparer">An <see cref="IEqualityComparer{T}"/> to compare keys</param>
    /// <returns>A dictionary where each value is an <see cref="IObservableGrouping{TKey, TElement}"/> object which contains a sequence of objects and a key</returns>
    /// <remarks>Groupings are retained once created, including for a key which is requested but not present, so a grouping may be empty; groupings are ordered by creation and the elements of a grouping by addition, neither of which necessarily matches the order of the collection as <see cref="Enumerable.ToLookup{TSource, TKey}(IEnumerable{TSource}, Func{TSource, TKey})"/> would; use <see cref="ObserveOrderBy(Expression{Func{TElement, IComparable}})"/> where a specific order is required. An element whose key is <c>null</c> is left out of the lookup and reported by <see cref="OperationFault"/> in an <see cref="EvaluationFaultException"/> naming the element, as one whose key selector faults is, until its key is no longer <c>null</c> or it leaves the collection. <paramref name="keyEqualityComparer"/> decides which grouping an element joins, whether a change of its key moves it, and which grouping a requested key finds. A key is re-read only when something the selector reads announces a change, so an element whose property raises no notification for a value equal to the one it held is not moved, whatever the comparer makes of the two; and a comparer which tells apart keys that default equality holds equal is told of such a change only where the observer subscribes directly to what the selector reads, as <see cref="ExpressionObserverOptions.UseObservationAcceleration"/> has it do where it can</remarks>
    [return: DisposeWhenDiscarded]
    IObservableLookupQuery<TKey, TElement> ObserveToLookup<TKey>(Expression<Func<TElement, TKey>> keySelector, IEqualityComparer<TKey> keyEqualityComparer)
        where TKey : notnull;

    /// <summary>
    /// Creates a collection that is kept consistent with this collection via a mechanism other than a simple lock (use <see cref="ObserveUsingSynchronizationCallbackEventually(object, CollectionSynchronizationCallback)"/> instead when this method may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="context">An object that is passed to the callback</param>
    /// <param name="synchronizationCallback">The callback that is invoked whenever access to the collection is required; you can use it to ensure that the collection is accessed by one thread at a time</param>
    /// <returns>A collection that is kept consistent with this collection via a mechanism other than a simple lock</returns>
    /// <remarks>Only a change of this collection has the callback called. Where an interrupt of a thread cuts a delivery short, or keeps this collection from showing a change until it is next used, the query shows its last whole contents until this collection next changes: no read, making of a query or an observation, addition or removal of a handler, disposal or change of anything else calls the callback for it, so that none waits for a callback whose thread needs a lock the caller holds</remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallback(object context, CollectionSynchronizationCallback synchronizationCallback);

    /// <summary>
    /// Creates a collection that is eventually kept consistent with this collection via a mechanism other than a simple lock (use this method instead of <see cref="ObserveUsingSynchronizationCallback(object, CollectionSynchronizationCallback)"/> when the same may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="context">An object that is passed to the callback</param>
    /// <param name="synchronizationCallback">The callback that is invoked whenever access to the collection is required; you can use it to ensure that the collection is accessed by one thread at a time</param>
    /// <returns>A collection that is kept consistent with this collection via a mechanism other than a simple lock</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationCallbackEventually(object context, CollectionSynchronizationCallback synchronizationCallback);

    /// <summary>
    /// Creates a collection that is kept consistent on a specified <see cref="SynchronizationContext"/> with this collection (use <see cref="ObserveUsingSynchronizationContextEventually(SynchronizationContext)"/> instead when this method may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="synchronizationContext">The <see cref="SynchronizationContext"/> on which to perform consistency operations</param>
    /// <returns>A collection that is kept consistent with this collection on <paramref name="synchronizationContext"/></returns>
    /// <remarks>
    /// An interrupt met as the context runs what the query hands it is given back as its thread would have met it: set again on a thread the context owns, at its next wait, and met and reported (<see cref="ObserverFaultKind.Interrupt"/>) on a thread of the pool, which no interrupt is ever left set on; a context which runs everything on one thread of the pool it holds for as long as it lives cannot be told from the pool, so an interrupt of that thread is reported, not set again on it; with a context which has no thread of its own, such as the base context, which runs what is posted on the thread pool and what is sent on the sending thread, reads are not serialized with deliveries, so reading element by element while a delivery runs can see a count and elements which disagree
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContext(SynchronizationContext synchronizationContext);

    /// <summary>
    /// Creates collection that is eventually made consistent on a specified <see cref="SynchronizationContext"/> with this collection (use this method instead of <see cref="ObserveUsingSynchronizationContext(SynchronizationContext)"/> when the same may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="synchronizationContext">The <see cref="SynchronizationContext"/> on which to perform consistency operations</param>
    /// <returns>A collection that is eventually made consistent with this collection on <paramref name="synchronizationContext"/></returns>
    /// <remarks>
    /// An interrupt met as the context runs what the query hands it is given back as its thread would have met it: set again on a thread the context owns, at its next wait, and met and reported (<see cref="ObserverFaultKind.Interrupt"/>) on a thread of the pool, which no interrupt is ever left set on; a context which runs everything on one thread of the pool it holds for as long as it lives cannot be told from the pool, so an interrupt of that thread is reported, not set again on it; with a context which has no thread of its own, such as the base context, which runs what is posted on the thread pool and what is sent on the sending thread, reads are not serialized with deliveries, so reading element by element while a delivery runs can see a count and elements which disagree
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext);

    /// <summary>
    /// Creates a collection that is kept consistent with this collection via monitored access to the specified lock object (use <see cref="ObserveUsingSyncRootEventually(object)"/> instead when this method may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="lockObject">The lock object</param>
    /// <returns>A collection that is kept consistent with this collection via monitored access to the specified lock object</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSyncRoot(object lockObject);

    /// <summary>
    /// Creates a collection that is eventually kept consistent with this collection via monitored access to the specified lock object (use this method instead of <see cref="ObserveUsingSyncRoot(object)"/> when the same may produce a deadlock and/or only eventual consistency is required)
    /// </summary>
    /// <param name="lockObject">The lock object</param>
    /// <returns>A collection that is kept consistent with this collection via monitored access to the specified lock object</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveUsingSyncRootEventually(object lockObject);

    /// <summary>
    /// Continuously filters the collection based on a predicate
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns>A collection that contains elements from this collection that satisfy the condition</returns>
    [return: DisposeWhenDiscarded]
    IObservableCollectionQuery<TElement> ObserveWhere(Expression<Func<TElement, bool>> predicate);
}
