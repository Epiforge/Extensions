# How a query follows its list

This is for whoever changes the engine. What a caller has to know stands in the documentation of the interfaces.

The other way of observing a lambda, by a graph, has [a page of its own](graph.md). It takes the place of what is said below of what becomes of a lambda expression. All the rest holds for both.

## Who hears whom

A `Source<T>` reads a list and is the only one to hear it. Each element stands in a `Subject<T>`, a place of the list. All of an observer who hear the same object of the app share one handler (`Hearing`), be they places which hold it or lambdas which get to it, since .NET copies an event's list of handlers for each that is added or removed. They are told in the order in which they came, and whoever comes while a change is told isn't told of that one. Each query over the source has a node for each element, and the nodes hang on the subject. A query tells of a change first the queries over it, then its consumers, who each have a handle. Nobody who joins or leaves looks at all the others there are, since one list may stand behind every element of another: more than a few readers of one query, or nodes of one subject, are kept so that each is found by itself (`Several`, `Crowd`).

## Who takes a query down

Its last holder may let go of it on any thread, also while another thread changes what it observes. A `Gate` lets in either changes or those who take queries down. If there is a change, whoever ends the last of them takes the query down and disposes of what its lambda made. Until then it may still tell. So whoever disposes never waits, and a change waits only while others take queries down. None of the app's code runs in that: `Discards.Run` keeps event accessors and handlers for just after it. What that disposes of may let go of more, any number of times over. None of it is taken care of inside the call which let go of it: the thread's sweep (`Discards`) or its emptying of the gate comes to it next, so that the depth of the stack doesn't grow with the number of elements.

**Nothing of a query runs, but to make it, unless the thread is inside that query's own gate.** There is one gate for an observer and one for each context which a copy is changed on, so that what was made on a screen's thread is disposed of there. So a concat or an `ObserveSelectMany` can hear a query which goes by another gate, and enters its own for that (`EnterFrom`). What a lambda reads enters it too (`Reach.ChangedBy`), and once more if it had to wait for the last step of a change (`ChangedInSteps`).

Queries of two gates may then hang nodes on one element. Each hears it inside its own gate, and from then on hanging and removing nodes takes a lock (`Gate.HaveMet`), since a thread inside one gate doesn't keep others from taking down what goes by the other.

One gate for all of an observer is meant so: a change of any list it observes puts off what is let go of, whichever query that is, until the change ends, and has it done on that thread. Several threads may be inside at once, each with a change of its own, and whoever ends last does it for all, so while changes always overlap, what was let go of waits and goes on hearing. An app which wants that apart uses an observer for each thread. An expression observer has a gate of its own, also beside its collection observer. One for both would save nothing, since what an expression reads of a query enters its gate either way.

## What becomes of a lambda expression

`LambdaReader` reads a lambda once. C# makes a new tree each time the app comes to a lambda, so `Plans` remembers what was read, for one which captures nothing and is written the same (`Written`), and for the very same body, as long as the app holds that; an ordering, a condition which is turned round, a lambda for a key and a value and one which is given nothing have a new one made of theirs each time. `Written` knows only the most common nodes and compares all that tells one from another. Whatever has another node in it, as a lambda inside, is read each time. The lambda which comes out shows each object it gets to just before it reads it, and asks for what it made before it makes it again. It shows them to a `Reach`. There is one for each element (`own`) and one for what was captured (`shared`).

`i => i.Friend.Score + captain.Score` becomes

```
own.See(0, i.Friend).Score + shared.See(0, captain).Score
```

`See` hears the object it is shown and lets go of the one it was shown before. The element itself isn't shown, since its subject hears it already. `i.Friend` is one step however often it is read, as is anything else that is only a name for what is there. Whatever a lambda makes, calls or asks a marked getter for has a step for each place, even if one node of the expression stands in several. Captured objects are taken out, so that the same code serves each lambda of this shape.

`i => new Made(i.Name)`, where `Made` is disposable, becomes

```
name = i.Name
own.From(0, 0, name)
own.IsMade(0) ? own.Made(0) : own.Make(0, new Made(name), false)
```

`From` notes each thing it is made from, and forgets that it was made if one is no longer the same. `Make` lets go of the one before. If a constructor or a marked method throws, what it was to replace is let go of, and so is what the lambda made and gave to it, unless the lambda caught that: then it may show what it gave. What was made from something which is let go of goes with it, in a branch which isn't taken as well (`Reach.Outdate`). Which steps get what another made is known once the lambda was read (`Step.GivenTo`), also through a structure, a method which wraps it, or an argument of an invocation. The objects themselves aren't compared, since an app may hand out one several times. If what is made anew equals the one before, that one stays, even if what it was made from is gone. All else which was made stays until it is given something else or the element leaves, whether or not the lambda still gets there. So a branch which is taken again finds its queries up to date, and need not read all their elements once more. What a lambda only hears in a branch is let go of as soon as it is read without a throw and doesn't get there (`Reach.End`). If that is shown again later, it counts as changed, since nobody listened meanwhile, and what is made from its contents is made anew.

Expressions are compared as they were written (`ExpressionEqualityComparer`): a method which writes `x => x.Range > now` for a query writes another object each time, which says the same. If it reads something of which `UnsaidFinder` knows that it may change without a word, it counts as another. Of a property which doesn't announce its changes nobody knows that, so such a query keeps the value of before.

**What a lambda gives somebody** is looked into where it stands: as `LambdaReader` goes down the expression, it carries along what is to be followed there (`Following`). Only code changes that, since only code can read what is in a collection. So whatever else stands in between, a condition, a conversion, a `try`, an array, needs no rule of its own.

- **A method,** a delegate or an operator may read anything, so everything on the way to it is followed: `Everything`.
- **A constructor** goes on having what it was given, and can follow it by itself. So only that is followed of which nobody can announce that it is another: what was captured, a query which the lambda makes, the element, and of any of these an entry, if it is an array, and a part which is a structure. That is `Origins`. What changes inside `i.Rows` doesn't count.
- **A query** follows what it is made from. `Nothing` is looked into for one, but for what is made on the way to it, such as a list which copies another.

What is followed for a method stays so for a constructor within it. Whether something announces its contents is asked of the object when it is shown, and not of its type. Of a number or a text nothing goes on, so nothing is followed there.

**Whether what is kept is given the same** is asked of each thing it is given: `From` compares what that yields. `Count` is given the number of the last change of each collection which was looked into on the way, if the lambda got there in this evaluation. Numbers only go up and none is used twice, so a change came later if its number is higher than all which were counted for the object. A constructor counts only what is of an origin and wasn't handed on by a method. What is only read on the way, such as the list in `lists[0]`, isn't counted. For a method marked with `[return: DisposeWhenDiscarded]` all counts that was looked into, at any depth.

**An object which the lambda makes for something kept is kept with it,** by the same rule, whether or not it is to be disposed of. In `i => new Tag(i.Name, new Label(i.Color))`, where the `Tag` is to be disposed of, the `Label` has a step as well and stays until `i.Color` changes. So the `Tag` is given the same one. What isn't made for something kept is made at each reading, and so is what a method within makes, unless it is to be disposed of. A structure has no step: it is compared by its fields.

**What is made for one object isn't given to another.** The constructor may have changed it: in `new Label(new StringBuilder(), i.Name)` the builder holds the name by then. So when the `Label` is made anew, `IsSettled` first forgets what was made for the one before, and what holds that is read once more. What is to be disposed of is the exception. It is given to the next as it is.

**What a reading changes itself** is read again until nothing changes any more: `i => Load(i) + i.Rows.Count` is right once that is over, however often `Load` has to be asked. Only a method which never stops needs an end. `Chain` knows which reading this thread is in, of whichever query. A change which a reading makes stands one deeper than that reading, and what hears it is read at that depth. A reading counts for its element once for each depth it calls from, each deeper than the last, so many which call for one sum count once. After ten thousand in one chain, what its further readings change calls only for those which changed nothing themselves, since a chain can't come back through them. So the last value of such a method stands, and whoever only reads what it changed is right. The count goes by who changes something and not by who has to be read again: in a row of elements where each hands something on to the next, every one does it once, however long the row is. A change which no reading made begins another chain. What a reading does to a list comes to the queries over it as any other change does, and isn't counted.

**Whoever holds a value disposes of it.** Each place of each element holds what the lambda made for it or a marked method handed it, and discards it when it is given something else or ends. No table says who else has the same object: an app which hands one out more than once counts its uses. What is discarded is disposed of only when the change is over (`Discards`), and behind each copy which still shows it (`Kept`). Something is held by more than one only where the engine itself passes it on: a query made for all elements, and what was made for a key, which stays when its element leaves (`Reach.Pass`). `Shared` counts those within their query. Equal queries which are shared have a handle for each who asked, so each disposes of their own. A place which is handed something keeps what it has if the two are equal, and discards the new one, or the same one again, so each call has its `Dispose` (`Reach.Make`). What decides everywhere is `EqualityComparer<T>.Default`: `Projection`, `Scalar`, `Flattening`, and what an object is made from (`Reach.From`). In those four the equal one may come from another place or element, whose end takes the old one with it. So they ask `Alike.Stays`, which has the old one stay only if both hold the same objects, wherever something may be disposed of: the lambda counts what it makes and the queries it gets to (`LambdaReader.ending`), and each query says whether it or one below does (`HoldsWhatMayEnd`). Only whether two queries may share is asked more strictly (`Alike`), since equals may still yield other texts.

**A query made from an array** which the lambda makes from nothing but what was captured is one for all elements, and so is that array. A query changes nothing it is given.

**What a getter returns** is kept as well where it is marked with `[return: DisposeWhenDiscarded]`. Nothing the lambda reads tells whether the getter would return another, so the object it is read of is shown, even if that is the element, and how often it announced the property is one of the things which count. That object is heard while another branch is taken as well, as is a collection something was made from, so that nothing announced meanwhile is missed. `i => i.Portrait` becomes

```
target = own.See(0, i)
own.From(2, 0, target)
own.From(2, 1, own.Announcements(1))
own.IsMade(2) ? own.Made(2) : own.Make(2, target.Portrait, false)
```

**What is made belongs to the element it is made for,** also if it is made from nothing of the element. Only a query made from nothing but what was captured is made once for all. `i => all.ObserveTake(limit)` becomes

```
query = all
count = limit
shared.From(0, 0, query)
shared.From(0, 1, count)
own.Hold(0, shared.IsMade(0) ? shared.Made(0) : shared.Make(0, query.ObserveTake(count), true))
```

`Hold` counts the elements which show it. If `limit` changes without a word, the next element which is evaluated gets a new query, and the others keep the old one, which is disposed of once none is left. The query which the next element would get goes too once no element shows it, and when the last element leaves, all goes which was kept for all of them. Where the lambda only reads a value of the query, as in `all.ObserveTake(limit).Count`, nobody could show it, so there is no `Hold`.

**Going through all elements,** when a query is made, when its list is reset or when something captured changes, reads what was captured once. The largest parts of the lambda which read only properties and indexers of captured things stand in a place of `SharedReach`. It keeps what the first element read there until the end of that pass. If something captured announces a change meanwhile, another pass follows. A part is kept only if something in it is heard, since nobody would say that anything else changed. A method is called for each element, as a method may return something else each time. An element which changes by itself reads everything anew.

**A pass ends before it began if nothing in common changed.** In `slice => slice.Start > DayOf(clock.Now)` the clock tells of a change each second, and the day stays as it was. So every part of a lambda which needs nothing of the element and carries nothing is compared with what it yielded before (`SharedReach.Compare`), also one which calls methods; a part within another is judged by that. First only an element which got to each part is read again (`Derived.IsAllAsBefore`). If all parts come out the same to the bit, no element can have another answer, and the others aren't read. All are read if anything else that was captured changed too (`Step.IsReadForEach`), if a part threw, if reading that one element replaced something which was made for it, or if a method yielded different values for different elements. They are also read if an object told that all of it changed, by an empty name, and the lambda calls methods: a method may have read anything of it.

**A large lambda is compiled in parts.** All that a method calls takes its place on the stack at once, whether or not it is reached, so a filter by 6,000 names, each of which asks a method, would need more than a thread has. `Splitter` makes a method of its own of each part of 1,000 nodes. It leaves alone what reads a variable declared outside it, handles exceptions or holds a lambda.

## What a screen may still show

A copy (`ObserveUsingSynchronizationContextEventually`, `...CallbackEventually`) shows its list as it was when its context last ran. So what a lambda made can't be disposed of where the list is changed, as soon as it isn't needed there.

**Who may still show such an object:** any copy which was there when the object left. A copy which a lambda made may itself have left by then. It hears nothing more, but whoever is over it, or another copy which shows it, still finds in it what it held.

**What the object waits for:** that the context of each such copy has run past the moment it left. It goes from copy to copy (`Kept`), and stands in the queue of each behind the changes which came before it. Once a copy has come by, it is through with that object: it has made the change which took the object away, or, if it left before, whatever shows the copy itself has had its turn.

**What ends the waiting at a copy:** its context comes by, or the copy is disposed of. The app disposes of a copy it made. One which a lambda made is itself such an object, and waits in the same way, but only for copies which are still there or which left later than it did (`ICopy.Left`).

**Why it needn't wait for one which left earlier:** that one can only be seen through a copy which shows it, and has to run past the leaving of both, or through a query the app made over it.

**Why no two wait for each other for good:** of two copies which left, only the earlier waits for the later. The one which left last waits for none but those still there. So once the app has disposed of its queries, the last goes at once, that lets the one before it go, and so on to the first, whether or not any context ever runs again.

Any other query a lambda made is disposed of at once. It belongs where the list is changed, and to let go of it from a screen's thread would change what hears that list.

## Whose key a grouping has

A grouping has the key which was found first, and holds all that the reading which gave it made (`Reach.Pass`). So the key stays as long as the grouping does, or, in a lookup, as long as the lookup, also when the element it was made for has gone. A key which a query below made is that query's, and is disposed of when its element leaves there. A key which a lookup was asked for is the app's.

## Equal queries

Two filters, orderings, casts, projections, flattenings, groupings or lookups over the same query are one if a `Likeness` says that they are equal: the same kind, the same shape of the lambda, the same things captured and the same culture. Lambdas inside are compared as they were written, and where one of them reads the element of the lambda around it, so is that lambda as a whole. Those which are given no lambda are one if they were given the same: another query, an element which can't be told apart, a place, a range. Whatever a new one could get another answer from isn't (`OfNet`): what runs the app's own code to compare or add elements, a total which rounds or may overflow on the way, and the greatest of values which can be equal without being the same, or which go by the culture. A query which yields one value keeps it when an equal one takes its place. If the two can be told apart, it is forgotten there and then (`Scalar.TellOutcome`): whoever has it goes on with it, and who asks next gets a new one. `RandomAnew` holds all of this against an observer which knows nothing yet. A list which announces nothing is read for each who asks, and the source of before is used only if it holds the same and that is nothing, or values which can't change: an object of the app's may have changed without a word. Each consumer has a handle of their own on it. The handle of a group is itself an element, so it is the same for all: whoever disposed of their groupings may go on hearing from a group until the last of those who have equal ones does. A projection which makes an object with `new`, or whose lambda gets something which may be disposed of, is each consumer's own. One which makes a structure with `new` is shared, and with it what the constructor made. A flattening is shared if its lambda is one call or property which is given nothing but its element, what that has, and constants (`SoleCall`): then nothing was made or handed on on the way to it, and what the call itself yields may be shown to several. `Twins` finds such a query for the observer, and forgets it when its last user lets go.

A query isn't shared where its lambda reads something which may change without a word that we can see: a field which isn't `readonly`, a captured local, a static property, an element of an array (`UnsaidFinder`). It misses an entry of an array of several dimensions, which C# writes as a call of `Get`, and what a lambda reads which is kept in a field and given to a method, so there the next consumer gets the value of before. While a change is told on this thread, a query may not have heard of it yet. One which was made since the innermost telling under way began (`Chain.BeginTelling`) read what is there now, and has heard of all that was told since, so it's found, unless it's taking a change itself or is between the steps of one. An older one is found too, unless it may have yet to be told, itself or through anything it's built on, at any depth. That is answered from the other end (`Followers`): beginning with whoever tells, it adds all who hear that, all built on those or read by their lambdas, and so on, until it comes upon the query or has them all. It looks at queries only, never at elements, once for each telling, and only when an older query is asked for. What a lambda reads may belong to another observer, which hears the same object by a handler of its own, so each observer knows of which others it ever read (`CollectionObserver.OthersRead`), and the search begins with those handlers as well. In a dictionary's telling every older query counts as behind. An equal query isn't found either while it, or anything it's built on, reads an object which refused to be heard: a new one asks that object again. So many views of one list make one query for each element which arrives, and not one each. It is kept beside the one there was, and takes its place when that is let go of. A lambda which reads a query that changes in several steps is read again after the last, so a query which still awaits that isn't found either. One made in an element's own handler, which hears before the engine does, may be an equal one which still has the value of before, and is right as soon as the change gets to it. So may one made while an object of the app passes on what another told it, as a `ReadOnlyObservableCollection` does: nobody tells the engine that the first has changed as well before the first does so itself. A query which is being built is no such change, so what its lambda makes for one element is shared with the next. A query with a fault is shared too, so what threw is evaluated anew only once the last who has it lets go.

## Operators of a dictionary which yield one value

These have no engine of their own. `Forwards.Then` hands out the pairs as a collection, makes the collection's operator over them, and has the pairs disposed of with it, or at once if the operator can't be made. The lambda for a key and a value becomes one for a pair, so equal conditions and orderings are shared as those of a collection are. `First` and `Last` order the pairs by key. What is cast or copied to a context goes by the order of the dictionary it was made from (`SortedIndex`).

## One change in several steps

An event of a collection describes one place. If a change of the list changes a query in two places, the query tells it in two steps, and holds what it never should have in between. Take `list` with 10, 20, 30 and 40, `list.ObserveTake(3)`, a filter over that which lets all through, and the sum over it. Now `list.Insert(0, 5)`:

| | `Steps` of the take | The take holds | The filter tells | The sum says |
|---|---:|---|---|---:|
| The take begins (`BeginSteps`), and those over it hear so (`HearSteps`) | 1 | 10 20 30 | | 60 |
| It tells that 30 left | 1 | 10 20 | Remove | 60 |
| It tells that 5 joined | 1 | 5 10 20 | Add | 60 |
| It ends (`EndSteps`), and the sum hears that the steps are taken (`StepsAreTaken`) | 0 | 5 10 20 | | 35 |

So a value never shows the 30 in between, and neither does an expression which reads the query: `Reach` waits by `ISteps.WhenTaken`. A query which is busy when the end reaches it has missed changes to take first. It notes the end in `stepsEnding` and hears it after them.

## Ahead and behind

**Whoever joins while a change is told starts either without it and hears of it, or with it and doesn't.** Most queries make each change right before they tell of it, one step after the other, so what stands is what was told. Groupings are the exception: one change may touch several, and all show it before the first tells, so that a lambda which reads two never sees half of it. So `Groups` has each of them `Settle` who is to hear before anybody does. Whoever joins later finds the change made. A query which was there before is behind until its turn comes. Anything new which changes several queries at once has to do the same.

**Each query by itself tells one change after the other.** One which is telling (`IsBusy`) notes what it hears meanwhile, and takes it afterward. One which isn't takes it at once, also inside a handler of another query. So the handlers of one query hear everything in the same order, and those of two may not. An order across all queries would need a queue on the path of every change.

**There is one way of counting who holds a query:** `CountIn`, also for a handle, and for one which `Lend` gives to a source. A grouping passes it on to the query which groups. A handle which is given back to the observer as a list or a dictionary of another type is read as if it were the app's, but by a handle of the source's own (`ILent`), so that it doesn't end with the consumer's.

A query may be asked while one below it has changed already and hasn't told it yet. It then is *behind*, and the query below, if it is a concat, is *ahead* of what it has told. `ChangesTold` counts what a query told or is about to, and whoever is over it remembers in `heard` how far it came. If the two differ, or changes are waiting in `missed`, it is behind.

Take `both = all.ObserveConcat(all)` over a and b, and `both.ObserveOrderBy(one => one.Score)`, where all have the same score. Now `list.Move(1, 0)`. `all` has b a at once, and tells the concat twice, once for each side:

| | First side | Second side | The concat shows | The ordering shows |
|---|---|---|---|---|
| `all` has moved | behind | behind | a b a b | a b a b |
| The first side has heard, and the concat tells of 1 to 0 | level | behind | b a a b | b a a b |
| The second side has heard, and the concat tells of 3 to 2 | level | level | b a b a | b a b a |

The concat keeps no elements. While a side is behind, it works out what that side held before from the change which `all` is telling (`ChangeTold`), and so shows a b there and not what `all` holds by now.

The ordering has to know which of two equals stands first below. If it is behind for the side they are of, their places can't be trusted yet. It notes that in `isToSettle`, begins steps of its own, and puts them in order (`Settle`) once it is behind for none.
