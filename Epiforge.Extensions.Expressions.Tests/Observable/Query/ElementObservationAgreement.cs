namespace Epiforge.Extensions.Expressions.Tests.Observable.Query;

/// <summary>
/// Queries which observe their elements themselves against the same queries building an observation of each element, which must be told apart by nothing a consumer can see: contents, the changes announced, their order, and faults
/// </summary>
/// <remarks>
/// Each row runs one scenario both ways and compares everything the query announced and held, so that what the row asserts is the agreement and not an account of what either does
/// </remarks>
[TestClass]
public class ElementObservationAgreement
{
    /// <summary>
    /// What a projection makes of an element, which is a new object every time it is evaluated
    /// </summary>
    public sealed class Tag(string? name)
    {
        public string? Name { get; } = name;
    }

    /// <summary>
    /// An element which, once armed, announces a change of its rank from within the next read of its partner
    /// </summary>
    public sealed class Reentrant :
        INotifyPropertyChanged
    {
        public Reentrant(WatchedMember partner, int rank)
        {
            this.partner = partner;
            this.rank = rank;
        }

        int armed;
        int armedRank;
        readonly WatchedMember partner;
        int rank;

        public WatchedMember Partner
        {
            get
            {
                if (Interlocked.Exchange(ref armed, 0) == 1)
                {
                    if (armedRank != 0)
                        rank = armedRank;
                    Interlocked.MemoryBarrier();
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
                }
                return partner;
            }
        }

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void Arm() =>
            Volatile.Write(ref armed, 1);

        /// <summary>
        /// Has the next read of the partner change the rank to the specified value and announce it
        /// </summary>
        public void ArmToChange(int rank)
        {
            armedRank = rank;
            Volatile.Write(ref armed, 1);
        }
    }

    /// <summary>
    /// An element which announces its changes with no sender
    /// </summary>
    public sealed class Senderless(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(null, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override string ToString() =>
            "senderless";
    }

    /// <summary>
    /// A value which announces its changes and does what it is told to as a handler is removed from it
    /// </summary>
    public sealed class Unhooking(int rank) :
        INotifyPropertyChanged
    {
        readonly object access = new();
        PropertyChangedEventHandler? handlers;
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
                Volatile.Read(ref handlers)?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public bool HasHandlers
        {
            get
            {
                lock (access)
                    return handlers is not null;
            }
        }

        public Action? Removing { get; set; }

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add
            {
                lock (access)
                    handlers += value;
            }
            remove
            {
                lock (access)
                    handlers -= value;
                Removing?.Invoke();
            }
        }
    }

    /// <summary>
    /// An element which sets the flag of another from within the next read of its own, and has a member it changes without announcing
    /// </summary>
    public sealed class Meddling(string name) :
        INotifyPropertyChanged
    {
        bool flag;

        public bool Flag
        {
            get
            {
                if (Meddled is { } meddled)
                {
                    Meddled = null;
                    meddled.Flag = true;
                }
                return flag;
            }
            set
            {
                flag = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Flag)));
            }
        }

        public bool IsListenedTo =>
            PropertyChanged is not null;

        public Meddling? Meddled { get; set; }

        public bool Quiet { get; private set; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void SetQuietWithoutAnnouncing(bool quiet) =>
            Quiet = quiet;

        public override string ToString() =>
            name;
    }

    /// <summary>
    /// A value which announces its changes and is equal to any other of its kind
    /// </summary>
    public sealed class Interchangeable(int rank) :
        INotifyPropertyChanged
    {
        int rank = rank;

        public int Rank
        {
            get => rank;
            set
            {
                rank = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Rank)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public override bool Equals(object? obj) =>
            obj is Interchangeable;

        public override int GetHashCode() =>
            0;
    }

    /// <summary>
    /// An element which announces nothing
    /// </summary>
    public sealed class Silent(int rank)
    {
        public int Rank { get; set; } = rank;

        public override string ToString() =>
            $"silent ({Rank})";
    }

    /// <summary>
    /// Values which are not of any element and which nothing announces a change to, one for each row which reads one, so that rows run side by side do not meet
    /// </summary>
    public static class Unannounced
    {
        public static Interchangeable Gate = new(0);
        public static int Offset;
        public static int Unreadable =>
            throw new InvalidOperationException("this value cannot be read");
        public static int Sign;
        public static int Threshold;
    }

    static string DescribeFault(Exception? fault) =>
        fault switch
        {
            null => "none",
            AggregateException aggregate => $"aggregate({string.Join("; ", aggregate.InnerExceptions.Select(DescribeFault))})",
            EvaluationFaultException evaluationFault => $"{evaluationFault.InnerException?.GetType().Name} at {evaluationFault.Element ?? "null"}",
            _ => fault.GetType().Name
        };

    /// <summary>
    /// Records every collection change and every change of fault a query announces, until disposed of
    /// </summary>
    static IDisposable Recording<TResult>(IObservableCollectionQuery<TResult> query, List<string> transcript, Func<TResult, string>? describe = null)
    {
        string item(object? value) =>
            value is TResult result && describe is not null ? describe(result) : value?.ToString() ?? "null";
        void collectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
            transcript.Add($"{e.Action} new {e.NewStartingIndex} [{string.Join(", ", e.NewItems?.Cast<object?>().Select(item) ?? [])}] old {e.OldStartingIndex} [{string.Join(", ", e.OldItems?.Cast<object?>().Select(item) ?? [])}]");
        void propertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(IObservableCollectionQuery<TResult>.OperationFault))
                transcript.Add($"fault {DescribeFault(query.OperationFault)}");
        }
        query.CollectionChanged += collectionChanged;
        ((INotifyPropertyChanged)query).PropertyChanged += propertyChanged;
        transcript.Add($"built [{string.Join(", ", query.Select(result => item(result)))}] fault {DescribeFault(query.OperationFault)}");
        return new Stopping(() =>
        {
            transcript.Add($"held [{string.Join(", ", query.Select(result => item(result)))}] fault {DescribeFault(query.OperationFault)}");
            query.CollectionChanged -= collectionChanged;
            ((INotifyPropertyChanged)query).PropertyChanged -= propertyChanged;
        });
    }

    sealed class Stopping(Action stop) :
        IDisposable
    {
        public void Dispose() =>
            stop();
    }

    /// <summary>
    /// Runs a scenario with elements observed by the query itself and with an observation built of each, recording what throws out of it, and requires the two transcripts to be the same
    /// </summary>
    static List<string> Transcribe(Action<bool, List<string>> scenario, bool observesElementsDirectly)
    {
        var transcript = new List<string>();
        try
        {
            scenario(observesElementsDirectly, transcript);
        }
        catch (Exception ex)
        {
            transcript.Add($"threw {ex.GetType().Name}");
        }
        return transcript;
    }

    static void RequireAgreement(Action<bool, List<string>> scenario)
    {
        var observed = Transcribe(scenario, false);
        var direct = Transcribe(scenario, true);
        Assert.AreEqual(string.Join(Environment.NewLine, observed), string.Join(Environment.NewLine, direct), "a query observing its elements itself did not announce and hold what the same query does building an observation of each element");
    }

    static void RequireAgreement(string[] transcribedDirectly, Action<bool, List<string>> scenario)
    {
        Transcribe(scenario, false);
        Assert.AreEqual(string.Join(Environment.NewLine, transcribedDirectly), string.Join(Environment.NewLine, Transcribe(scenario, true)), "a query observing its elements itself did not announce and hold, in its order, what it does taking each change at its turn");
    }

    [TestMethod]
    public void AFilterReadsAnUnannouncedValueForEachElementAsItArrives() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            Unannounced.Threshold = 5;
            var standing = new WatchedMember("standing", 7);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { standing });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(member => member.Rank > Unannounced.Threshold);
            using (Recording(query, transcript))
            {
                Unannounced.Threshold = 10;
                source.Add(new WatchedMember("arriving", 7));
                standing.Rank = 8;
                source.Reset(new[] { new WatchedMember("after reset", 7) });
            }
        });

    [TestMethod]
    public void AProjectionReadsAnUnannouncedValueForEachElementAsItArrives() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            Unannounced.Offset = 100;
            var standing = new WatchedMember("standing", 7);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { standing });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Rank + Unannounced.Offset);
            using (Recording(query, transcript))
            {
                Unannounced.Offset = 1000;
                source.Add(new WatchedMember("arriving", 7));
                standing.Rank = 8;
                source.Reset(new[] { new WatchedMember("after reset", 7) });
            }
        });

    [TestMethod]
    public void AnOrderingReadsAnUnannouncedValueForEachElementAsItArrives() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            Unannounced.Sign = 1;
            var first = new WatchedMember("first", 1);
            var second = new WatchedMember("second", 2);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { first, second });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank * Unannounced.Sign));
            using (Recording(query, transcript))
            {
                Unannounced.Sign = -1;
                source.Add(new WatchedMember("third", 3));
                source.Add(new WatchedMember("fourth", 4));
                first.Rank = 5;
            }
        });

    [TestMethod]
    public void AFilterReadingAMemberWhoseChangesAreIgnoredIsBuilt() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
            options.AddIgnoredPropertyChangeNotification(typeof(WatchedMember).GetProperty(nameof(WatchedMember.Rank))!);
            var high = new WatchedMember("high", 5);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { high, new WatchedMember("low", 1) });
            using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(options)).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(member => member.Rank > 3);
            using (Recording(query, transcript))
            {
                high.Rank = 0;
                source.Add(new WatchedMember("arriving", 9));
            }
        });

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryOfElementsWhichAnnounceNothingReadingAMemberWhoseChangesAreIgnoredIsBuilt(string kind) =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
            options.AddIgnoredPropertyChangeNotification(typeof(Silent).GetProperty(nameof(Silent.Rank))!);
            var high = new Silent(5);
            var source = new ObservableRangeCollection<Silent>(new[] { high, new Silent(1) });
            using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(options)).ObserveReadOnlyList(source);
            void changes()
            {
                high.Rank = 0;
                source.Add(new Silent(9));
                source.Add(kind is "order by" ? high : new Silent(0));
                source.RemoveAt(0);
            }
            switch (kind)
            {
                case "where":
                    using (var where = sourceQuery.ObserveWhere(silent => silent.Rank > 3))
                    using (Recording(where, transcript))
                        changes();
                    break;
                case "select":
                    using (var select = sourceQuery.ObserveSelect(silent => silent.Rank + 1))
                    using (Recording(select, transcript))
                        changes();
                    break;
                default:
                    using (var orderBy = sourceQuery.ObserveOrderBy(silent => (IComparable)silent.Rank))
                    using (Recording(orderBy, transcript))
                        changes();
                    break;
            }
        });

    [TestMethod]
    public void AnAbsentElementMeetingAMemberWhoseChangesAreIgnoredFaultsTheQueryAndNotTheSource() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var options = new ExpressionObserverOptions { ObservesElementsDirectly = observesElementsDirectly };
            options.AddIgnoredPropertyChangeNotification(typeof(WatchedMember).GetProperty(nameof(WatchedMember.Rank))!);
            var present = new WatchedMember("present", 5);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { present });
            using var sourceQuery = new CollectionObserver(ExpressionObserverHelpers.Create(options)).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(member => member.Rank > 3 && member.Name!.Length > 0);
            using (Recording(query, transcript))
            {
                source.Add(null!);
                transcript.Add($"the source holds {source.Count}");
                present.Name = string.Empty;
                source.RemoveAt(1);
                source.Add(new WatchedMember("arriving", 9));
            }
        });

    [TestMethod]
    public void AnOrderingAnnouncesAFaultThrownAgainAsOften() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var nameless = new WatchedMember(null, 2);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("named", 1), nameless });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank + member.Name!.Length));
            using (Recording(query, transcript))
            {
                nameless.Rank = 3;
                nameless.Rank = 4;
                nameless.Name = "now named";
            }
        });

    [TestMethod]
    public void AFilterAnnouncesWhatASharedValueMovesInTheSameOrder() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var gate = new WatchedMember("gate", 9);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("a", 5) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveWhere(member => member.Rank > gate.Rank);
            using (Recording(query, transcript))
            {
                source.Insert(0, new WatchedMember("b", 5));
                source.Insert(1, new WatchedMember("c", 5));
                gate.Rank = 1;
                gate.Rank = 9;
            }
        });

    [TestMethod]
    public void AProjectionAnnouncesWhatASharedValueMovesInTheSameOrder() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var gate = new WatchedMember("gate", 9);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("a", 5) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Rank + gate.Rank);
            using (Recording(query, transcript))
            {
                source.Insert(0, new WatchedMember("b", 6));
                source.Insert(1, new WatchedMember("c", 7));
                gate.Rank = 1;
            }
        });

    [TestMethod]
    public void AnOrderingAnnouncesWhatASharedValueMovesInTheSameOrder() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var gate = new WatchedMember("gate", 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("a", 5) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank * gate.Rank));
            using (Recording(query, transcript))
            {
                source.Insert(0, new WatchedMember("b", 6));
                source.Insert(1, new WatchedMember("c", 7));
                source.Add(new WatchedMember("d", 4));
                gate.Rank = -1;
            }
        });

    [TestMethod]
    public void AProjectionMakesAResultForEachOccurrenceOfAnElement() =>
        RequireAgreement(
        [
            "built [twice, twice] fault none",
            "the two results are one object: True",
            "Replace new 0 [renamed] old 0 [twice]",
            "Replace new 1 [renamed] old 1 [twice]",
            "the two results are one object: True",
            "Add new 2 [renamed] old -1 []",
            "the first and third results are one object: True",
            "held [renamed, renamed, renamed] fault none"
        ], (observesElementsDirectly, transcript) =>
        {
            var twice = new WatchedMember("twice", 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { twice, twice });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => new Tag(member.Name));
            using (Recording(query, transcript, tag => tag.Name ?? "null"))
            {
                transcript.Add($"the two results are one object: {ReferenceEquals(query[0], query[1])}");
                twice.Name = "renamed";
                transcript.Add($"the two results are one object: {ReferenceEquals(query[0], query[1])}");
                source.Add(twice);
                transcript.Add($"the first and third results are one object: {ReferenceEquals(query[0], query[2])}");
            }
        });

    [TestMethod]
    public void AProjectionCountsAFaultForEachOccurrenceOfAnElement() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var twice = new WatchedMember(null, 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { twice, twice });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Name!.Length);
            using (Recording(query, transcript))
            {
                source.RemoveAt(0);
                twice.Name = "named";
            }
        });

    [TestMethod]
    public void AnElementAnnouncingFromWithinAReadIsStillFollowedThroughWhatItRead() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var partner = new WatchedMember("partner", 10);
            var element = new Reentrant(partner, 1);
            var source = new ObservableRangeCollection<Reentrant>();
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(reentrant => reentrant.Partner.Rank + reentrant.Rank);
            using (Recording(query, transcript))
            {
                element.Arm();
                source.Add(element);
                partner.Rank = 20;
                element.Arm();
                element.Rank = 2;
                partner.Rank = 30;
            }
        });

    [TestMethod]
    public void AnElementFollowedThroughAReferenceIsTakenAsItsObservationAnnouncesIt() =>
        RequireAgreement(
        [
            "built [12, 111, 13] fault none",
            "Replace new 0 [17] old 0 [12]",
            "Replace new 1 [116] old 1 [111]",
            "Replace new 2 [18] old 2 [13]",
            "Replace new 1 [111] old 1 [116]",
            "held [17, 111, 18] fault none"
        ], (observesElementsDirectly, transcript) =>
        {
            var gate = new WatchedMember("gate", 10);
            var partner = new WatchedMember("partner", 100);
            var followed = new WatchedMember("followed", 1) { Partner = partner };
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("first", 2), followed, new WatchedMember("last", 3) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Rank + gate.Rank + (member.Partner != null ? member.Partner.Rank : 0));
            using (Recording(query, transcript))
            {
                var undone = false;
                void undo(object? sender, NotifyCollectionChangedEventArgs e)
                {
                    if (undone || e.NewItems is null || !e.NewItems.Contains(116))
                        return;
                    undone = true;
                    partner.Rank = 95;
                }
                query.CollectionChanged += undo;
                gate.Rank = 15;
                query.CollectionChanged -= undo;
            }
        });

    [TestMethod]
    public void AnElementAnnouncingWithNoSenderIsEvaluatedAgain() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var senderless = new Senderless(1);
            var source = new ObservableRangeCollection<Senderless>(new[] { senderless });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(element => element.Rank * 2);
            using (Recording(query, transcript))
                senderless.Rank = 5;
        });

    [TestMethod]
    public void AMemberReadOnlyInAnOperandNotReachedDoesNotHaveAProjectionMadeAgain() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var member = new WatchedMember("named", 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { member });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(element => element.Rank > 0 || element.Name == "other" ? new Tag("made") : null);
            using (Recording(query, transcript, tag => tag?.Name ?? "null"))
            {
                var made = query[0];
                member.Name = "renamed";
                transcript.Add($"the result is the one it was: {ReferenceEquals(made, query[0])}");
                member.Rank = 0;
                member.Name = "other";
            }
        });

    [TestMethod]
    public void AnElementArrivingAfterAValueWasReplacedByAnEqualOneFollowsTheNewOne() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var first = new Interchangeable(3);
            var second = new Interchangeable(3);
            Unannounced.Gate = first;
            var source = new ObservableRangeCollection<WatchedMember>(new[] { new WatchedMember("standing", 5) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Rank + Unannounced.Gate.Rank);
            using (Recording(query, transcript))
            {
                Unannounced.Gate = second;
                source.Add(new WatchedMember("arriving", 5));
                second.Rank = 30;
                first.Rank = 300;
            }
        });

    [TestMethod]
    public void AChangeMadeWhileAnotherIsAnnouncedIsHeldByTheTimeItReturns() =>
        RequireAgreement(
        [
            "built [10, 20] fault none",
            "Replace new 0 [40] old 0 [10]",
            "after the change made from within the announcement the query holds [40, 20]",
            "Replace new 1 [70] old 1 [20]",
            "held [40, 70] fault none"
        ], (observesElementsDirectly, transcript) =>
        {
            var first = new WatchedMember("first", 1);
            var second = new WatchedMember("second", 2);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { first, second });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(member => member.Rank * 10);
            using (Recording(query, transcript))
            {
                var cascaded = false;
                void cascade(object? sender, NotifyCollectionChangedEventArgs e)
                {
                    if (cascaded)
                        return;
                    cascaded = true;
                    second.Rank = 7;
                    transcript.Add($"after the change made from within the announcement the query holds [{string.Join(", ", query)}]");
                }
                query.CollectionChanged += cascade;
                first.Rank = 4;
                query.CollectionChanged -= cascade;
            }
        });

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AQueryOfNoElementsReadsNoValueItsExpressionReads(string kind) =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var source = new ObservableRangeCollection<WatchedMember>();
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using IDisposable query = kind switch
            {
                "where" => sourceQuery.ObserveWhere(member => member.Rank > Unannounced.Unreadable),
                "select" => sourceQuery.ObserveSelect(member => member.Rank + Unannounced.Unreadable),
                _ => sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank + Unannounced.Unreadable))
            };
            transcript.Add("built");
        });

    [TestMethod]
    [DataRow("where")]
    [DataRow("select")]
    [DataRow("order by")]
    public void AnElementAnnouncingFromWithinItsFirstReadArrivesOnce(string kind) =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var element = new Reentrant(new WatchedMember("partner", 10), 1);
            var source = new ObservableRangeCollection<Reentrant>(new[] { new Reentrant(new WatchedMember("other", 3), 2) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            void arrive()
            {
                element.Arm();
                source.Add(element);
                element.Rank = 5;
            }
            switch (kind)
            {
                case "where":
                    using (var where = sourceQuery.ObserveWhere(reentrant => reentrant.Partner.Name != null && reentrant.Rank > 0))
                    using (Recording(where, transcript, reentrant => $"reentrant {reentrant.Rank}"))
                    {
                        arrive();
                        transcript.Add($"the query counts {where.Count}");
                    }
                    break;
                case "select":
                    using (var select = sourceQuery.ObserveSelect(reentrant => (reentrant.Partner.Name != null ? 100 : 0) + reentrant.Rank))
                    using (Recording(select, transcript))
                        arrive();
                    break;
                default:
                    using (var orderBy = sourceQuery.ObserveOrderBy(reentrant => (IComparable)((reentrant.Partner.Name != null ? 100 : 0) + reentrant.Rank)))
                    using (Recording(orderBy, transcript, reentrant => $"reentrant {reentrant.Rank}"))
                    {
                        arrive();
                        transcript.Add($"the query counts {orderBy.Count}");
                    }
                    break;
            }
        });

    [TestMethod]
    public void AMemberReadOnlyInAnOperandNotReachedDoesNotHaveAValueHoldingAReferenceMadeAgain() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var member = new WatchedMember("named", 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { member });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveSelect(element => new KeyValuePair<int, object?>(element.Rank, element.Rank > 100 ? element.Name : new object()));
            using (Recording(query, transcript, pair => $"{pair.Key}"))
            {
                member.Name = "renamed";
                member.Rank = 2;
            }
        });

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeMadeWhileAnotherThreadsChangeOfAnotherElementIsReadIsHeldByTheTimeItReturns(bool observesElementsDirectly)
    {
        var patience = TimeSpan.FromSeconds(10);
        var held = new ConcurrentChange.Gated(1);
        var other = new ConcurrentChange.Gated(2);
        var source = new ObservableRangeCollection<ConcurrentChange.Gated>(new[] { held, other });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(gated => gated.Value * 10);
        held.Arm();
        var changing = Task.Run(() => held.Change(5));
        Assert.IsTrue(held.Reading.Wait(patience), "the first change never had its element read");
        var seen = Task.Run(() =>
        {
            other.Change(9);
            return query[1];
        });
        var returned = seen.Wait(patience);
        held.Released.Set();
        Assert.IsTrue(changing.Wait(patience), "the first change never finished");
        Assert.IsTrue(returned, "the second change did not return while the first element was being read");
        if (observesElementsDirectly)
            Assert.AreEqual(90, query[1], "a thread which changed an element did not find its change in the query once the change of another element, part way through as it returned, had finished");
        else
            Assert.AreEqual(90, seen.Result, "a thread which changed an element did not find its change in the query once the change returned, another thread being part way through a change of another element");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AChangeAnElementMakesFromWithinItsFirstReadIsHeldAsItArrives(string kind, bool handlerThrows) =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var element = new Reentrant(new WatchedMember("partner", 10), 1);
            var source = new ObservableRangeCollection<Reentrant>(new[] { new Reentrant(new WatchedMember("other", 3), 2) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            void throwing(object? sender, NotifyCollectionChangedEventArgs e) =>
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            void arrive(INotifyCollectionChanged query)
            {
                element.ArmToChange(50);
                if (handlerThrows)
                    query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
                try
                {
                    source.Add(element);
                }
                catch (InvalidOperationException)
                {
                    transcript.Add("the arrival threw");
                }
                finally
                {
                    if (handlerThrows)
                        query.CollectionChanged -= throwing;
                }
            }
            switch (kind)
            {
                case "where":
                    using (var where = sourceQuery.ObserveWhere(reentrant => reentrant.Rank > 20 && reentrant.Partner.Name != null || reentrant.Rank > 40))
                    using (Recording(where, transcript, reentrant => $"reentrant {reentrant.Rank}"))
                        arrive(where);
                    break;
                case "select":
                    using (var select = sourceQuery.ObserveSelect(reentrant => reentrant.Rank + (reentrant.Partner.Name != null ? 100 : 0)))
                    using (Recording(select, transcript))
                        arrive(select);
                    break;
                default:
                    using (var orderBy = sourceQuery.ObserveOrderBy(reentrant => (IComparable)(reentrant.Rank + (reentrant.Partner.Name != null ? 100 : 0))))
                    using (Recording(orderBy, transcript, reentrant => $"reentrant {reentrant.Rank}"))
                        arrive(orderBy);
                    break;
            }
        });

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnOrderingByTwoKeysHoldsAChangeAnElementMakesFromWithinItsFirstReadThoughAHandlerThrowsAsTheFirstKeyTakesIt(bool observesElementsDirectly)
    {
        var first = new Reentrant(new WatchedMember("first", 10), 30);
        var second = new Reentrant(new WatchedMember("second", 70), 50);
        var arriving = new Reentrant(new WatchedMember("arriving", 100), 1);
        var source = new ObservableRangeCollection<Reentrant>(new[] { first, second });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveOrderBy((reentrant => (IComparable)reentrant.Rank, false), (reentrant => (IComparable)(reentrant.Rank + reentrant.Partner.Rank), false));
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        void throwing(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == NotifyCollectionChangedAction.Move)
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
        }
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
        arriving.ArmToChange(50);
        try
        {
            source.Add(arriving);
        }
        catch (InvalidOperationException)
        {
        }
        query.CollectionChanged -= throwing;
        CollectionAssert.AreEqual(new[] { first, second, arriving }, query.ToList(), "an ordering by two keys did not hold a change an element made from within its first read, a handler having thrown as the first key took it");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("where not", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("where not", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AChangeAnArrivingElementMakesToAnotherFromWithinItsFirstReadLeavesTheQueryHoldingWhatItsSourceDoes(string kind, bool observesElementsDirectly)
    {
        var standing = new Meddling("standing");
        var arriving = new Meddling("arriving");
        var source = new ObservableRangeCollection<Meddling>(new[] { standing });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(meddling => meddling.Flag),
            "where not" => sourceQuery.ObserveWhere(meddling => !meddling.Flag),
            "select" => sourceQuery.ObserveSelect(meddling => meddling.Flag),
            _ => sourceQuery.ObserveOrderBy(meddling => (IComparable)meddling.Flag)
        };
        object[] expected() =>
            kind switch
            {
                "where" => source.Where(meddling => meddling.Flag).Cast<object>().ToArray(),
                "where not" => source.Where(meddling => !meddling.Flag).Cast<object>().ToArray(),
                "select" => source.Select(meddling => (object)meddling.Flag).ToArray(),
                _ => source.OrderBy(meddling => meddling.Flag).Cast<object>().ToArray()
            };
        var announced = query.Cast<object>().ToList();
        void announcing(object? sender, NotifyCollectionChangedEventArgs e)
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add:
                    announced.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<object>());
                    break;
                case NotifyCollectionChangedAction.Remove:
                    announced.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                    break;
                case NotifyCollectionChangedAction.Replace:
                    for (var i = 0; i < e.NewItems!.Count; ++i)
                        announced[e.NewStartingIndex + i] = e.NewItems[i]!;
                    break;
                case NotifyCollectionChangedAction.Move:
                    announced.RemoveRange(e.OldStartingIndex, e.OldItems!.Count);
                    announced.InsertRange(e.NewStartingIndex, e.NewItems!.Cast<object>());
                    break;
                default:
                    announced.Clear();
                    announced.AddRange(query.Cast<object>());
                    break;
            }
        }
        ((INotifyCollectionChanged)query).CollectionChanged += announcing;
        arriving.Meddled = standing;
        source.Insert(0, arriving);
        CollectionAssert.AreEqual(expected(), query.Cast<object>().ToArray(), "the query did not hold what its source does once the arrival was over");
        CollectionAssert.AreEqual(expected(), announced, "what the query announced, taken in order, did not make what its source holds once the arrival was over");
        standing.Flag = false;
        arriving.Flag = true;
        CollectionAssert.AreEqual(expected(), query.Cast<object>().ToArray(), "the query did not hold later changes of the two elements");
        CollectionAssert.AreEqual(expected(), announced, "what the query announced, taken in order, did not make what its source holds after later changes of the two elements");
        ((INotifyCollectionChanged)query).CollectionChanged -= announcing;
        ((IDisposable)query).Dispose();
        Assert.IsFalse(standing.IsListenedTo, "the element which was changed is still listened to, the query having been disposed of");
        Assert.IsFalse(arriving.IsListenedTo, "the element which arrived is still listened to, the query having been disposed of");
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryHoldsEveryOccurrenceOfAnElementThoughAHandlerThrowsAsTheFirstIsAnnounced(string kind, bool observesElementsDirectly)
    {
        var element = new WatchedMember("element", 1);
        var other = new WatchedMember("other", 4);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, other, element });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => member.Rank % 2 == 0),
            "select" => sourceQuery.ObserveSelect(member => member.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank)
        };
        using ((IDisposable)query)
        {
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            var announcements = 0;
            void throwing(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            try
            {
                element.Rank = 6;
            }
            catch (InvalidOperationException)
            {
            }
            ((INotifyCollectionChanged)query).CollectionChanged -= throwing;
            var held = string.Join(", ", query.Cast<object>().Select(item => item is WatchedMember member ? $"{member.Rank}" : $"{item}"));
            Assert.AreEqual(kind == "order by" ? "4, 6, 6" : "6, 4, 6", held, "a query did not hold every occurrence of an element which changed, a handler having thrown as the first was announced");
        }
    }

    [TestMethod]
    [DataRow("where", false)]
    [DataRow("select", false)]
    [DataRow("order by", false)]
    [DataRow("where", true)]
    [DataRow("select", true)]
    [DataRow("order by", true)]
    public void AQueryHoldsEveryElementThoughAHandlerThrowsAsTheFirstIsAnnouncedOnAChangeOfWhatItsLambdaShares(string kind, bool observesElementsDirectly)
    {
        var shared = new Unhooking(1);
        var first = new WatchedMember("first", 1);
        var second = new WatchedMember("second", 2);
        var third = new WatchedMember("third", 3);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { first, second, third });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        IEnumerable query = kind switch
        {
            "where" => sourceQuery.ObserveWhere(member => (member.Rank + shared.Rank) % 2 == 0),
            "select" => sourceQuery.ObserveSelect(member => member.Rank + shared.Rank),
            _ => sourceQuery.ObserveOrderBy(member => (IComparable)(member.Rank * shared.Rank))
        };
        using ((IDisposable)query)
        {
            var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
            using var reported = onPurpose.Expect();
            var announcements = 0;
            void throwing(object? sender, NotifyCollectionChangedEventArgs e)
            {
                if (++announcements == 1)
                    throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
            }
            ((INotifyCollectionChanged)query).CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
            try
            {
                shared.Rank = kind == "order by" ? -1 : 2;
            }
            catch (InvalidOperationException)
            {
            }
            ((INotifyCollectionChanged)query).CollectionChanged -= throwing;
            var held = string.Join(", ", query.Cast<object>().Select(item => item is WatchedMember member ? member.Name : $"{item}"));
            var expected = kind switch
            {
                "where" => "second",
                "select" => "3, 4, 5",
                _ => "third, second, first"
            };
            Assert.AreEqual(expected, held, "a query did not hold every element once what its lambda shares had changed, a handler having thrown as the first was announced");
        }
    }

    [TestMethod]
    public void AnObservationAnnouncesAChangeThoughAHandlerOfAnotherObservationOfTheSameChangeThrows()
    {
        var element = new WatchedMember("element", 1);
        var observer = ExpressionObserverHelpers.Create(new ExpressionObserverOptions());
        using var first = observer.Observe(member => member.Rank + 1, element);
        using var second = observer.Observe(member => member.Rank + 2, element);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        first.PropertyChanged += onPurpose.Handler<PropertyChangedEventHandler>((sender, e) => throw onPurpose.Keep(new InvalidOperationException("a handler of the first observation's announcements threw")));
        var announced = 0;
        second.PropertyChanged += (sender, e) => ++announced;
        try
        {
            element.Rank = 6;
        }
        catch (InvalidOperationException)
        {
        }
        Assert.AreNotEqual(0, announced, "an observation did not announce a change, a handler of another observation of the same change having thrown");
    }

    [TestMethod]
    public void AThreadPartWayThroughAChangeOfAnElementHeldTwiceDoesNotWaitOnAHandlerBeingRemovedAsTheQueryIsDisposedOf()
    {
        var patience = TimeSpan.FromSeconds(10);
        var shared = new Unhooking(1);
        var element = new WatchedMember("element", 1);
        var source = new ObservableRangeCollection<WatchedMember>(new[] { element, element });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        var query = sourceQuery.ObserveSelect(member => member.Rank + shared.Rank);
        Assert.IsTrue(ElementObservation.IsObservedDirectly(element), "the query does not observe its elements itself");
        using var announced = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        var parked = 0;
        var resumed = 0;
        query.CollectionChanged += (sender, e) =>
        {
            if (Interlocked.Exchange(ref parked, 1) == 0)
            {
                announced.Set();
                resume.Wait(patience);
                Volatile.Write(ref resumed, 1);
            }
        };
        var changingThread = 0;
        var changing = Task.Run(() =>
        {
            Volatile.Write(ref changingThread, Environment.CurrentManagedThreadId);
            element.Rank = 5;
        });
        Assert.IsTrue(announced.Wait(patience), "the change of the element's first occurrence was never announced");
        var removedOn = 0;
        var removedAfterAnnouncement = false;
        shared.Removing = () =>
        {
            Volatile.Write(ref removedOn, Environment.CurrentManagedThreadId);
            removedAfterAnnouncement = Volatile.Read(ref resumed) != 0;
        };
        var disposing = Task.Run(query.Dispose);
        Assert.IsTrue(disposing.Wait(TimeSpan.FromSeconds(3)), "disposing of the query waited on a handler parked part way through a change of an element the query held twice");
        resume.Set();
        Assert.IsTrue(changing.Wait(patience), "the change never finished");
        Assert.AreEqual(Volatile.Read(ref changingThread), Volatile.Read(ref removedOn), "the handler was not removed from what the selector shares on the thread whose change was part way through");
        Assert.IsTrue(removedAfterAnnouncement, "the handler was removed from what the selector shares before the change's announcement finished");
        Assert.IsFalse(shared.HasHandlers, "the query left a handler on what the selector shares");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AChangeLeftToAThreadWhoseOwnAnnouncementThrowsIsStillTaken(bool observesElementsDirectly)
    {
        var patience = TimeSpan.FromSeconds(10);
        var held = new ConcurrentChange.Gated(1);
        var source = new ObservableRangeCollection<ConcurrentChange.Gated>(new[] { held });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(gated => gated.Value * 10);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        void throwing(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems is not null && e.NewItems.Contains(50))
                throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
        }
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwing);
        held.Arm();
        var changing = Task.Run(() => held.Change(5));
        Assert.IsTrue(held.Reading.Wait(patience), "the first change never had its element read");
        var left = Task.Run(() => held.Change(9));
        try
        {
            left.Wait(TimeSpan.FromSeconds(1));
        }
        catch (AggregateException)
        {
        }
        held.Released.Set();
        try
        {
            Assert.IsTrue(changing.Wait(patience), "the first change never finished");
        }
        catch (AggregateException)
        {
        }
        try
        {
            Assert.IsTrue(left.Wait(patience), "the second change never finished");
        }
        catch (AggregateException)
        {
        }
        query.CollectionChanged -= throwing;
        Assert.AreEqual(90, query[0], "the query did not hold the second change of an element, which arrived while the first was being read, a handler of the first's announcement having thrown");
    }

    [TestMethod]
    public void AnOrderingTakesAChangeAHandlerMakesPartWayThroughArrivalsThereAndThen() =>
        RequireAgreement((observesElementsDirectly, transcript) =>
        {
            var standing = new WatchedMember("standing", 1);
            var source = new ObservableRangeCollection<WatchedMember>(new[] { standing, new WatchedMember("second", 20), new WatchedMember("third", 40) });
            using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
            using var query = sourceQuery.ObserveOrderBy(member => (IComparable)member.Rank);
            using (Recording(query, transcript))
            {
                var changed = false;
                void change(object? sender, NotifyCollectionChangedEventArgs e)
                {
                    if (changed)
                        return;
                    changed = true;
                    standing.Rank = 35;
                    transcript.Add($"after the change made from within the announcement the query holds [{string.Join(", ", query)}]");
                }
                query.CollectionChanged += change;
                source.AddRange(new[] { new WatchedMember("low", 10), new WatchedMember("middle", 30), new WatchedMember("high", 50), new WatchedMember("lowest", 0) });
                query.CollectionChanged -= change;
            }
        });

    /// <summary>
    /// An element which refers to a value whose reads a test can hold
    /// </summary>
    public sealed class Referring :
        INotifyPropertyChanged
    {
        ConcurrentChange.Gated? partner;

        public ConcurrentChange.Gated? Partner
        {
            get => partner;
            set
            {
                partner = value;
                Interlocked.MemoryBarrier();
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Partner)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnElementWhichBeginsToFollowAReferenceHoldsWhatItRefersToThoughItChangedMeanwhile(bool observesElementsDirectly)
    {
        var patience = TimeSpan.FromSeconds(10);
        var beginning = new Referring();
        var source = new ObservableRangeCollection<Referring>(new[] { beginning });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(referring => referring.Partner != null ? referring.Partner.Value : 0);
        var referredTo = new ConcurrentChange.Gated(1);
        referredTo.Arm();
        var beginningToFollow = Task.Run(() => beginning.Partner = referredTo);
        Assert.IsTrue(referredTo.Reading.Wait(patience), "the element's change never had what it refers to read");
        var held = new ConcurrentChange.Gated(50);
        held.Arm();
        var arriving = Task.Run(() => source.Add(new Referring { Partner = held }));
        if (!observesElementsDirectly)
            Assert.IsTrue(held.Reading.Wait(patience), "the arriving element never had what it refers to read");
        referredTo.Released.Set();
        Thread.Sleep(250);
        referredTo.Change(2);
        held.Released.Set();
        Assert.IsTrue(arriving.Wait(patience), "the element never arrived");
        Assert.IsTrue(beginningToFollow.Wait(patience), "the element's change never finished");
        Assert.AreEqual(2, query[0], "the query did not hold what the element refers to, which changed while the element was beginning to follow it");
    }

    [TestMethod]
    public void ChangesOfTwoElementsAreBothHeldThoughAHandlerOfOneAnnouncementThrows()
    {
        var patience = TimeSpan.FromSeconds(10);
        var held = new ConcurrentChange.Gated(1);
        var left = new ConcurrentChange.Gated(2);
        var source = new ObservableRangeCollection<ConcurrentChange.Gated>(new[] { held, left });
        using var sourceQuery = ElementObservation.Observer(true).ObserveReadOnlyList(source);
        using var query = sourceQuery.ObserveSelect(gated => gated.Value);
        var onPurpose = new ThrownOnPurpose(ObserverFaultKind.ConsumerHandler);
        using var reported = onPurpose.Expect();
        var thrown = false;
        void throwOnce(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (thrown)
                return;
            thrown = true;
            throw onPurpose.Keep(new InvalidOperationException("a handler of the query's announcements threw"));
        }
        query.CollectionChanged += onPurpose.Handler<NotifyCollectionChangedEventHandler>(throwOnce);
        held.Arm();
        var changing = Task.Run(() => held.Change(5));
        Assert.IsTrue(held.Reading.Wait(patience), "the first change never had its element read");
        var leaving = Task.Run(() => left.Change(9));
        try
        {
            Assert.IsTrue(leaving.Wait(patience), "the second change did not return while the first element was being read");
        }
        catch (AggregateException)
        {
        }
        held.Released.Set();
        try
        {
            Assert.IsTrue(changing.Wait(patience), "the first change never finished");
        }
        catch (AggregateException)
        {
        }
        query.CollectionChanged -= throwOnce;
        Assert.IsTrue(thrown, "the handler was never raised");
        Assert.AreEqual(5, query[0], "the query did not hold a change of one element, a handler of one of its announcements having thrown");
        Assert.AreEqual(9, query[1], "the query did not hold a change of another element, a handler of one of its announcements having thrown");
    }

    [TestMethod]
    [DataRow("where", true)]
    [DataRow("where", false)]
    [DataRow("select", true)]
    [DataRow("select", false)]
    [DataRow("order by", true)]
    [DataRow("order by", false)]
    public void AQueryCanBeReadWhileAnElementIsBeingRead(string kind, bool observesElementsDirectly)
    {
        var gated = new ConcurrentChange.Gated(1);
        var source = new ObservableRangeCollection<ConcurrentChange.Gated>(new[] { gated });
        using var sourceQuery = ElementObservation.Observer(observesElementsDirectly).ObserveReadOnlyList(source);
        Func<int> count;
        IDisposable query;
        switch (kind)
        {
            case "where":
                var where = sourceQuery.ObserveWhere(element => element.Value > 0);
                (count, query) = (() => where.Count(_ => true), where);
                break;
            case "select":
                var select = sourceQuery.ObserveSelect(element => element.Value + 1);
                (count, query) = (() => select.Count(_ => true), select);
                break;
            default:
                var orderBy = sourceQuery.ObserveOrderBy(element => (IComparable)element.Value);
                (count, query) = (() => orderBy.Count(_ => true), orderBy);
                break;
        }
        using (query)
        {
            gated.Arm();
            var changing = Task.Run(() => gated.Change(2));
            Assert.IsTrue(gated.Reading.Wait(TimeSpan.FromSeconds(10)), "the change never had the element read");
            var counting = Task.Run(count);
            var counted = counting.Wait(TimeSpan.FromSeconds(3));
            gated.Released.Set();
            Assert.IsTrue(changing.Wait(TimeSpan.FromSeconds(10)), "the change never finished");
            Assert.IsTrue(counted, "the query could not be read while one of its elements was being read, so the element was read under the query's lock");
            Assert.AreEqual(1, counting.Result);
        }
    }
}
