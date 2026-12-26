# Upgrading From 8.0.0
This goes from 8.0.0 of Epiforge.Extensions.Expressions to 9.0.0, with the versions of the other packages which come with it. The release notes of each package say what else changed.

## Should You Upgrade?
For most people, we think so. 8.0.0 can give a wrong result without reporting anything: a sum which counts an element twice, a filter which stays wrong after a handler of another query changes its list, or an average of integers whose total passes the range of their type. 9.0.0 fixes these and others like them. It has known problems of its own, but most of them need something unusual to happen. The release notes describe them, with a way to avoid each where we know one.

You may be better off staying on 8.0.0 if it has served you well and:
- your application spends much of its time adding, removing and changing elements. Most changes are slower in 9.0.0, and the release notes say by how much.
- you bind a WPF list straight to a concatenation of a collection and a part of it, and cannot bind it to `ObserveIndividualChanges()` instead.
- you rely on catching what your own handlers throw where you make a change. 9.0.0 reports those exceptions on `UnhandledException` instead, and one which no handler marks as `Handled` ends the process.

## What to Change
**`IExpressionObserver` has a new member, `UseObservationAcceleration`.** If you implement the interface, add the property and have it return what your `UseDirectSubscription` returned. You can then remove `UseDirectSubscription`, which is obsolete and now returns the new one by default. A class compiled against 8.0.0 fails to load with a `TypeLoadException` until you do. If you only use `ExpressionObserver`, there is nothing to do but change the old name for the new one where the compiler warns.

**`IReadOnlyObservableRangeDictionary<TKey, TValue>` now includes `INotifyPropertyChanged`, and so does `IObservableRangeDictionary<TKey, TValue>`.** If you implement either one, add the `PropertyChanged` event, and raise it for `Count` and for `Item[]` when they change. Only a dictionary whose contents never change can leave it silent. If you only use them, there is nothing to do: `ReadOnlyObservableRangeDictionary<TKey, TValue>` now announces both, so an observed expression that reaches its `Count` through a property, such as `() => view.Columns.Count`, follows it. In 8.0.0 it kept the old count.

In Blazor, `Observed(() => columns.Count)` now renders again when the count of a wrapper changes; before, it never did, even with the wrapper in a local variable.

An expression that reads the wrapper more than once, such as `() => columns.Count + columns["a"]`, can announce a value in between when one change alters both, just as it does over the dictionary itself.

**A WPF list bound straight to a concatenation of a collection and a part of it,** such as `all.ObserveConcat(all.ObserveWhere(...))`, can throw as an item is added or removed, which is reported on `UnhandledException` and ends the process if no handler marks it as `Handled`, and can keep a row for an item which is gone. In 8.0.0 this worked, but for removing the only item. Bind to `ObserveIndividualChanges()` of the concatenation instead, which is the way to bind any query to such a control: WPF's lists have always refused a change of several items at once, and a query can announce one, in 8.0.0 too.

**A method which makes a new object each time can be called more often.** Where an expression reads from what such a method returns, as `x => x.Account.Balance + x.GetItems().Count` does, one change of `Balance` now calls `GetItems` three times, where 8.0.0 called it twice, and once more for each further object the expression reads through: five times beside three. It costs the same with `ObservesElementsDirectly` on or off. The expression is evaluated again because an object replaced while it's read has to be told from one made afresh. Return the same object while nothing has changed, or have the method return the value itself, and one change calls it once. If the method makes something to be disposed of, such as a query, mark its return value with `DisposeWhenDiscarded`: it's then made once and kept until what it was made from is replaced.
