namespace Epiforge.Extensions.Expressions.Observable.Query;

public partial interface IObservableDictionaryQuery<TKey, TValue>
{
    /// <summary>
    /// What tells two keys apart, for a dictionary made from this one
    /// </summary>
    internal IEqualityComparer<TKey> KeyComparer =>
        EqualityComparer<TKey>.Default;

    /// <summary>
    /// What the dictionary sorts its keys by, or <c>null</c> if it doesn't
    /// </summary>
    internal IComparer<TKey>? KeyOrder =>
        null;

    /// <summary>
    /// Continuously applies an accumulator function to each key/value pair of the dictionary
    /// </summary>
    /// <typeparam name="TAccumulate">The type of the accumulator value</typeparam>
    /// <typeparam name="TResult">The type of the resulting value</typeparam>
    /// <param name="seedFactory">A method to produce the initial accumulator value when the dictionary changes</param>
    /// <param name="func">An accumulator method to be invoked on each key/value pair</param>
    /// <param name="resultSelector">A method to transform the final accumulator value into the result value</param>
    /// <returns>The transformed final accumulator value</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveAggregate<TAccumulate, TResult>(Func<TAccumulate> seedFactory, Func<TAccumulate, TKey, TValue, TAccumulate> func, Func<TAccumulate, TResult> resultSelector) =>
        ObservePairs().Then(pairs => pairs.ObserveAggregate(seedFactory, Forwards.OverPair(func), resultSelector));

    /// <summary>
    /// Continuously determines whether all key/value pairs of the dictionary satisfy a condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns><c>true</c> when every key/value pair of the dictionary passes the test in the specified predicate, or if the sequence is empty; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAll(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObservePairs().Then(pairs => pairs.ObserveAll(Forwards.OverPair(predicate)));

    /// <summary>
    /// Continuously determines whether the dictionary contains any key/value pairs
    /// </summary>
    /// <returns><c>true</c> if the dictionary contains any key/value pairs; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAny() =>
        ObservePairs().Then(static pairs => pairs.ObserveAny());

    /// <summary>
    /// Continuously determines whether any key/value pairs of the dictionary satisfies a condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns><c>true</c> if any key/value pairs in the dictionary pass the test in the specified predicate; otherwise, <c>false</c></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<bool> ObserveAny(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObservePairs().Then(pairs => pairs.ObserveAny(Forwards.OverPair(predicate)));

    /// <summary>
    /// Continuously computes the average of the values in the dictionary
    /// </summary>
    /// <returns>The average value of the dictionary</returns>
    /// <remarks>The average is of the same type as the values, so a dictionary of an integral type yields an integral average</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveAverage() =>
        ObserveAverage((key, value) => value);

    /// <summary>
    /// Continuously computes the average of the values that are obtained by invoking a transform function on each key/value pairs of the dictionary
    /// </summary>
    /// <typeparam name="TResult">The type of the values being averaged</typeparam>
    /// <param name="selector">A transform function to apply to each key/value pair</param>
    /// <returns>The average value of the dictionary</returns>
    /// <remarks>The average is of type <typeparamref name="TResult"/>, so select a fractional type if a fractional average is wanted</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveAverage<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        ObservePairs().Then(pairs => pairs.ObserveAverage(Forwards.OverPair(selector)));

    /// <summary>
    /// Continuously casts the values of the dictionary to the specified type
    /// </summary>
    /// <typeparam name="TResult">The type to cast the values</typeparam>
    /// <returns>Each key/value pair of the dictionary with the value cast to the specified type</returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TResult> ObserveCast<TResult>() =>
        ObserveSelect((key, value) => key, (key, value) => (TResult)(object?)value!, KeyComparer).SortedBy(KeyOrder);

    /// <summary>
    /// Continuously determines the number of key/value pairs in the dictionary
    /// </summary>
    /// <returns>The number of key/value pairs in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<int> ObserveCount() =>
        ObservePairs().Then(static pairs => pairs.ObserveCount());

    /// <summary>
    /// Continuously determines the number of key/value pairs in the dictionary which satisfy a condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns>The number of key/value pairs in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<int> ObserveCount(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObservePairs().Then(pairs => pairs.ObserveCount(Forwards.OverPair(predicate)));

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary
    /// </summary>
    /// <returns>The first key/value pair in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst() =>
        ObserveFirst(KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the first key/value pair in the dictionary that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns>The first key/value pair in the dictionary that passes the test in the predicate function</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveFirst(predicate, KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary
    /// </summary>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns>The first key/value pair in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(IComparer<TKey> comparer) =>
        ObservePairs().Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveFirst());

    /// <summary>
    /// Continuously returns the first key/value pair in the dictionary that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns>The first key/value pair in the dictionary that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirst(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        ObservePairs().Then(pairs => pairs.ObserveWhere(Forwards.OverPair(predicate))).Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveFirst());

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary, or a default value if the dictionary contains no key/value pairs
    /// </summary>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty; otherwise, the first key/value pair in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault() =>
        ObserveFirstOrDefault(KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary that satisfies a condition or a default value if no such key/value pair is found
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty or if no key/value pair passes the test specified by <paramref name="predicate"/>; otherwise, the first key/value pair in the dictionary that passes the test specified by <paramref name="predicate"/></returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveFirstOrDefault(predicate, KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary, or a default value if the dictionary contains no key/value pairs
    /// </summary>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty; otherwise, the first key/value pair in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(IComparer<TKey> comparer) =>
        ObservePairs().Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveFirstOrDefault());

    /// <summary>
    /// Continuously returns the first key/value pair of the dictionary that satisfies a condition or a default value if no such key/value pair is found
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty or if no key/value pair passes the test specified by <paramref name="predicate"/>; otherwise, the first key/value pair in the dictionary that passes the test specified by <paramref name="predicate"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveFirstOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        ObservePairs().Then(pairs => pairs.ObserveWhere(Forwards.OverPair(predicate))).Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveFirstOrDefault());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary
    /// </summary>
    /// <returns>The value at the last position in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast() =>
        ObserveLast(KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <returns>The last key/value pair in the dictionary that passes the test in the predicate function</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveLast(predicate, KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary
    /// </summary>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns>The value at the last position in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(IComparer<TKey> comparer) =>
        ObservePairs().Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveLast());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary that satisfies a specified condition
    /// </summary>
    /// <param name="predicate">A function to test each key/value pair for a condition</param>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns>The last key/value pair in the dictionary that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLast(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        ObservePairs().Then(pairs => pairs.ObserveWhere(Forwards.OverPair(predicate))).Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveLast());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary, or a default value if the dictionary contains no key/value pairs
    /// </summary>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty; otherwise, the last key/value pair in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault() =>
        ObserveLastOrDefault(KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary that satisfies a condition or a default value if no such key/value pair is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty or if no key/value pairs pass the test in the predicate function; otherwise, the last key/value pair that passes the test in the predicate function</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TKey"/> is sealed or a value type and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two keys could be compared without a comparer, and the dictionary sorts its keys by no comparer of its own</exception>
    /// <remarks>
    /// The order is the one the dictionary sorts its keys by, which filtering, casting or synchronizing it keeps, and otherwise that of the default comparer of <typeparamref name="TKey"/>. A dictionary behind a read-only wrapper is taken for one with no order of its own, so pass the comparer
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObserveLastOrDefault(predicate, KeyOrder ?? Forwards.DefaultOrder<TKey>());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary, or a default value if the dictionary contains no key/value pairs
    /// </summary>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty; otherwise, the last key/value pair in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(IComparer<TKey> comparer) =>
        ObservePairs().Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveLastOrDefault());

    /// <summary>
    /// Continuously returns the last key/value pair of the dictionary that satisfies a condition or a default value if no such key/value pair is found
    /// </summary>
    /// <param name="predicate">A function to test each element for a condition</param>
    /// <param name="comparer">The comparer to use when comparing keys in the dictionary</param>
    /// <returns><c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary is empty or if no key/value pairs pass the test in the predicate function; otherwise, the last key/value pair that passes the test in the predicate function</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveLastOrDefault(Expression<Func<TKey, TValue, bool>> predicate, IComparer<TKey> comparer) =>
        ObservePairs().Then(pairs => pairs.ObserveWhere(Forwards.OverPair(predicate))).Then(those => those.ObserveOrderByKey(comparer)).Then(static ordered => ordered.ObserveLastOrDefault());

    /// <summary>
    /// Continuously returns the maximum value in the dictionary
    /// </summary>
    /// <returns>The maximum value in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TValue"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over unless there are no others, where the maximum is null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveMax() =>
        ObserveMax((key, value) => value);

    /// <summary>
    /// Continuously invokes a transform function on each key/value pair of the dictionary and returns the maximum value
    /// </summary>
    /// <typeparam name="TResult">The type of the maximum value</typeparam>
    /// <param name="selector">A transform function to apply to each key/value pair</param>
    /// <returns>The maximum value in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over unless there are no others, where the maximum is null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMax<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        ObservePairs().Then(pairs => pairs.ObserveMax(Forwards.OverPair(selector)));

    /// <summary>
    /// Continuously returns the minimum value in the dictionary
    /// </summary>
    /// <returns>The minimum value in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TValue"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over unless there are no others, where the minimum is null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveMin() =>
        ObserveMin((key, value) => value);

    /// <summary>
    /// Continuously invokes a transform function on each key/value pair of the dictionary and returns the minimum value
    /// </summary>
    /// <typeparam name="TResult">The type of the minimum value</typeparam>
    /// <param name="selector">A transform function to apply to each key/value pair</param>
    /// <returns>The minimum value in the dictionary</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TResult"/> is sealed or a value type, isn't nullable, and implements neither <see cref="IComparable{T}"/> for itself nor <see cref="IComparable"/>, so that no two of its values could be compared without a comparer</exception>
    /// <remarks>Null values are passed over unless there are no others, where the minimum is null</remarks>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveMin<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        ObservePairs().Then(pairs => pairs.ObserveMin(Forwards.OverPair(selector)));

    /// <summary>
    /// Continuously filters the values of the dictionary based on a specified type
    /// </summary>
    /// <typeparam name="TResult">The type to filter the values of the dictionary on</typeparam>
    /// <returns>A dictionary that contains key/value pairs from this dictionary for which the values are of type <typeparamref name="TResult"/></returns>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TResult> ObserveOfType<TResult>() =>
        ObserveWhere((key, value) => value is TResult).Then(static those => those.ObserveCast<TResult>());

    /// <summary>
    /// Continuously returns the only key/value pair of the dictionary, and becomes faulted if there is not exactly one key/value pair in the dictionary
    /// </summary>
    /// <returns>The single key/value pair of the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle() =>
        ObservePairs().Then(static pairs => pairs.ObserveSingle());

    /// <summary>
    /// Continuously returns the only key/value pair of the dictionary that satisfies a specified condition, and becomes faulted if there is not exactly one such key/value pair
    /// </summary>
    /// <param name="predicate">A function to test an key/value pair for a condition</param>
    /// <returns>The single key/value pair of the dictionary that satisfies a condition</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingle(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObservePairs().Then(pairs => pairs.ObserveSingle(Forwards.OverPair(predicate)));

    /// <summary>
    /// Continuously returns the only key/value pair of the dictionary, or a default value if the dictionary is empty; becomes faulted if there is more than one key/value pair in the dictionary
    /// </summary>
    /// <returns>The single key/value pair of the dictionary, or <c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if the dictionary contains no key/value pairs</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault() =>
        ObservePairs().Then(static pairs => pairs.ObserveSingleOrDefault());

    /// <summary>
    /// Continuously returns the only key/value pair of the dictionary that satisfies a specified condition or a default value if no such key/value pair exists; becomes faulted if more than one key/value pair satisfies the condition
    /// </summary>
    /// <param name="predicate">A function to test an key/value pair for a condition</param>
    /// <returns>The single key/value pair of the dictionary that satisfies the condition, or <c>default</c>(<see cref="KeyValuePair{TKey, TValue}"/>) if no such key/value pair is found</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<KeyValuePair<TKey, TValue>> ObserveSingleOrDefault(Expression<Func<TKey, TValue, bool>> predicate) =>
        ObservePairs().Then(pairs => pairs.ObserveSingleOrDefault(Forwards.OverPair(predicate)));

    /// <summary>
    /// Continuously computes the sum of the values in the dictionary
    /// </summary>
    /// <returns>The sum of the values in the dictionary</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TValue> ObserveSum() =>
        ObserveSum((key, value) => value);

    /// <summary>
    /// Continuously computes the sum of the values that are obtained by invoking a transform function on each key/value pair of the dictionary
    /// </summary>
    /// <typeparam name="TResult">The type of the values being summed</typeparam>
    /// <param name="selector">A transform function to apply to each key/value pair</param>
    /// <returns>The sum of the projected values</returns>
    [return: DisposeWhenDiscarded]
    IObservableScalarQuery<TResult> ObserveSum<TResult>(Expression<Func<TKey, TValue, TResult>> selector) =>
        ObservePairs().Then(pairs => pairs.ObserveSum(Forwards.OverPair(selector)));

    /// <summary>
    /// Continuously copies the dictionary, with each change made to the copy later, on the specified context
    /// </summary>
    /// <param name="synchronizationContext">The <see cref="SynchronizationContext"/> on which to perform consistency operations</param>
    /// <returns>A dictionary that is eventually made consistent with this dictionary on <paramref name="synchronizationContext"/></returns>
    /// <remarks>
    /// All holds that is said of <see cref="IObservableCollectionQuery{TElement}.ObserveUsingSynchronizationContextEventually"/> about threads, about what is disposed of when, and about copying last. But one which a lambda made is disposed of as soon as the lambda no longer needs it, so make it outside.
    /// </remarks>
    [return: DisposeWhenDiscarded]
    IObservableDictionaryQuery<TKey, TValue> ObserveUsingSynchronizationContextEventually(SynchronizationContext synchronizationContext) =>
        ObservePairs().Then(pairs => pairs.ObserveUsingSynchronizationContextEventually(synchronizationContext)).Then(copy => copy.ObserveToDictionary(pair => pair.Key, pair => pair.Value, KeyComparer).SortedBy(KeyOrder));

    /// <summary>
    /// Yields the pairs in a collection
    /// </summary>
    internal IObservableCollectionQuery<KeyValuePair<TKey, TValue>> ObservePairs() =>
        ObserveToCollection((key, value) => new KeyValuePair<TKey, TValue>(key, value));
}
