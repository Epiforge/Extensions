# The graph, and how it is held against the accelerated way

With `UseObservationAcceleration = false`, a lambda is observed by a graph which has one node for each of its parts. It performs poorly by comparison, and isn't there to be used in an app. It's there as a model of correctness: something a person can follow from top to bottom, to see what should happen, and to compare with what the accelerated way does. [queries.md](queries.md) is about that one.

## Walking it

Take `order => order.IsOpen ? order.Total + order.Lines : 0`. Each part is a node, and each node is a class in `Observable` named after the expression it stands for:

```
ObservableConditionalExpression          order.IsOpen ? ... : 0
├─ ObservableMemberExpression            order.IsOpen
│  └─ ObservableConstantExpression       the order
├─ ObservableBinaryExpression            order.Total + order.Lines
│  ├─ ObservableMemberExpression         order.Total
│  └─ ObservableMemberExpression         order.Lines
└─ ObservableConstantExpression          0
```

* `ExpressionObserver.GetObservableExpression` makes the node of an expression, or finds it: equal parts share one, also between separate observations of one observer. The element has been put in the parameter's place by then, so each element has a graph of its own.
* `OnInitialization` has a node get its operands and subscribe to them. `Evaluate` works out its value from theirs. `Evaluation` is the value, or what was thrown.
* A node hears what its own part can announce, and no more: a member hears that property. Where a value comes from somewhere, the node also hears what changes inside it, for as long as something above reads that (`HearContents`). It tells those above what kind of change that was (`Inside`): an object which is to be disposed of is made anew only for one in something of which nobody can announce that it is another, and anything else is evaluated for each.
* When the value of a node changes, it tells those above it (`IObservableExpressionDependent`), up to the uppermost. If the value is the same as before (`Alike`), it goes no further.
* A branch is made when it's first taken, and stays from then on.

`GraphObservation` holds the uppermost node and tells the query, or the observation, that its lambda is to be read again. From there on, both ways are the same code.

To walk it in a debugger, observe with the option off, put a breakpoint in `Evaluate` of the class you care about, and go up the call stack. A change reaches a node by `EvaluateOnce`, which sees to it that one thread at a time evaluates the node and that it is evaluated again where something changed meanwhile. The node then takes its new value in `Took`, which tells the nodes above it.

## Whether both agree

`TheGraphAndTheAcceleratedWayAgree` in `Epiforge.Extensions.Expressions.Tests` gives the same lambdas and the same changes to both and compares what a consumer sees. It's an ordinary test, and the place to begin:

```
dotnet test Epiforge.Extensions.Expressions.Tests --filter TheGraphAndTheAcceleratedWayAgree
```

`Epiforge.Extensions.Expressions.WithoutAcceleration.Tests` runs all the other tests by the graph. Those marked `[NotByTheGraph]` are left out, each with its reason.

**At each release,** also run the random lambdas by hand, over seeds which weren't used before. The numbers are the first seed and how many:

```
dotnet run -c Release --project Epiforge.Extensions.Expressions.Instruments -f net10.0 -- lambdas 1 700
```

It observes each lambda both ways and compares both with what the compiler makes of it. If the two don't agree, find out why before the release. Either of them may be the wrong one.

The other instruments in that project are about the accelerated way. Run them when something in it has changed.

## Where they differ on purpose

The graph keeps the value of each part until something says that the part changed. The accelerated way evaluates the lambda anew, and keeps only what it has to. All of these follow from that:

* **How often** your getters and methods are called, and how often an object which needs no disposal is made anew.
* **What announces nothing,** such as a field or a captured local, may be read again sooner by one than by the other.
* **Equal parts share what they make.** `x => new Box(5)` makes one box for all elements by the graph, and one for each by the accelerated way. If something changes that box, by the graph the change shows in every element, and it doesn't go away. That equal parts are one is what makes this a graph, so it stays. That each element gets an object of its own is for the tests to say, and for the compiled lambda.
* **An object which the lambda makes and a method then changes.** The graph keeps the object and goes on with it. With `static string Written(StringBuilder builder, string name) => builder.Append(name).ToString()`, `x => Written(new StringBuilder(), x.Name)` yields "a" and later "ab" by the graph, but "b" by the accelerated way, which is right. With two elements named a and b, the graph is wrong from the start: both share one builder, so it yields "a" and "ab" where "a" and "b" are right, and they stay so. `x => new StringBuilder().Append(x.Name).ToString()` even goes on yielding "a", since `Append` returns the same object as before.
* **The box of a structure** is kept as such an object is. If a method takes the structure as an interface and changes it, or is called on it through a cast to one, the next call gets it changed. And if the structure announces its changes, the method gets it with the graph's handler in its event.
* **A structure which changes itself** is called on a copy, unless it stands in an entry of an array of one dimension or in a field which isn't readonly. A field of a structure counts only if that structure stands in such a place itself. There the graph's own box changes, and not the field or the array. The compiled lambda also changes a parameter.
* **What a delegate is called on** is heard only by the graph: what is in it if it's a collection, as with `Func<int, bool> has = numbers.Contains`, or that all of it changed at once. The accelerated way doesn't listen to it.
* **A property which announces itself whenever it is read** never comes to rest for the graph, which says so with an `InvalidOperationException`.
* **A part made for a whole which threw** is kept for the next try, and disposed of with the graph.
* **A reading which changes what was already read.** The graph doesn't read that again, but for a condition whose branch changes it.
* **A branch which isn't taken any more** is still heard and evaluated by the graph. What it makes is made anew at once when that is to be another, and by the accelerated way only if the branch is taken again. Both keep what was made there until then.
* **An object which many read** has a handler of the graph beside that of the queries over it, so it isn't told to the one before the other. If it refused to be heard, the graph asks it again when somebody else reads it, as the accelerated way does, but not for an equal query over another query. Those who read it are then told in the order in which they first did.
* **What needs disposal** is disposed of during the change, not after it.
* **In a handler** which is told of a change, a query which the handler builds may still show what was before the change, until the change is over. And a query which is disposed of in its own handler may leave what was read of it as it was in the middle of its change.
* **`ConditionAsync`:** a canceled one goes on listening until the value of its condition changes.
* **The order of a dictionary** isn't announced, so what depends on it, such as `Last()`, stays as it was after a move.
* **A collection inside a structure which the lambda makes** isn't heard for a constructor it's given to.

The graph also refuses what C# doesn't write into an expression tree: nodes of your own, an array read by `Expression.ArrayAccess`, and a `catch` which names what it caught or has a filter. The fault is then a `NotSupportedException`. And it doesn't follow what the conversion of a `??` reads from elsewhere.
