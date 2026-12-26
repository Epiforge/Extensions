namespace Epiforge.Extensions.Components.Tests;

[TestClass]
public class DynamicPropertyChangeNotifier
{
    public class Derivation :
        Components.DynamicPropertyChangeNotifier
    {
        static readonly PropertyChangedEventArgs propertyChangedEventArgs = new(nameof(Text));
        static readonly PropertyChangingEventArgs propertyChangingEventArgs = new(nameof(Text));

        public Derivation(ILogger<Derivation> logger, string text)
        {
            Logger = logger;
            this.text = text;
        }

        string? nullableText;
        string text;

        public string? NullableText
        {
            get => nullableText;
            set => SetBackedProperty(ref nullableText, in value);
        }

        public string? NullableTexttWithNullEqualityComparer
        {
            get => nullableText;
            set => SetBackedProperty(ref nullableText, in value, (IEqualityComparer<string?>)null!);
        }

        public string? NullableTextWithoutIn
        {
            get => nullableText;
            set => SetBackedProperty(ref nullableText, value);
        }

        public string Text
        {
            get => text;
            set => SetBackedProperty(ref text, in value);
        }

        public string TextWithCachedEventArgs
        {
            get => text;
            set => SetBackedProperty(ref text, in value, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public string TextWithoutInAndCachedEventArgs
        {
            get => text;
            set => SetBackedProperty(ref text, value, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public string TextWithCachedChangedEventArgsOnly
        {
            get => text;
            set => SetBackedProperty(ref text, in value, null!, propertyChangedEventArgs);
        }

        public string TextWithCachedChangingEventArgsOnly
        {
            get => text;
            set => SetBackedProperty(ref text, in value, propertyChangingEventArgs, null!);
        }

        public string TextWithCachedEventArgsAndNullComparer
        {
            get => text;
            set => SetBackedProperty(ref text, in value, null!, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public string TextWithoutIn
        {
            get => text;
            set => SetBackedProperty(ref text, value);
        }

        public string TextWithoutInAndNullComparer
        {
            get => text;
            set => SetBackedProperty(ref text, value, (IEqualityComparer<string>)null!);
        }

        public string TextWithoutInWithCachedChangedEventArgsOnly
        {
            get => text;
            set => SetBackedProperty(ref text, value, null!, propertyChangedEventArgs);
        }

        public string TextWithoutInWithCachedChangingEventArgsOnly
        {
            get => text;
            set => SetBackedProperty(ref text, value, propertyChangingEventArgs, null!);
        }

        public string TextWithoutInWithCachedEventArgsAndNullComparer
        {
            get => text;
            set => SetBackedProperty(ref text, value, null!, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public void NullPropertyChangedEventArgs() =>
            OnPropertyChanged((PropertyChangedEventArgs)null!);

        public void NullPropertyChangedName() =>
            OnPropertyChanged((string?)null);

        public void NullPropertyChangingEventArgs() =>
            OnPropertyChanging((PropertyChangingEventArgs)null!);

        public void NullPropertyChangingName() =>
            OnPropertyChanging((string?)null);
    }

    [TestMethod]
    public void NullEqualityComparer() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                NullableTexttWithNullEqualityComparer = "bruh"
            };
        });

    [TestMethod]
    public void NullEqualityComparerWithoutIn() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithoutInAndNullComparer = "bruh"
            };
        });

    [TestMethod]
    public void NullPropertyChangedEventArgs() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            var derivation = new Derivation(Substitute.For<ILogger<Derivation>>(), "text");
            derivation.NullPropertyChangedEventArgs();
        });

    // Removed as some frameworks allow null or zero-length property names to denote a full object reset

    //[TestMethod]
    //[ExpectedException(typeof(ArgumentNullException))]
    //public void NullPropertyChangedName()
    //{
    //    var derivation = new Derivation(Substitute.For<ILogger<Derivation>>(), "text");
    //    derivation.NullPropertyChangedName();
    //}

    [TestMethod]
    public void NullPropertyChangingEventArgs() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            var derivation = new Derivation(Substitute.For<ILogger<Derivation>>(), "text");
            derivation.NullPropertyChangingEventArgs();
        });

    // Removed as some frameworks allow null or zero-length property names to denote a full object reset

    //[TestMethod]
    //[ExpectedException(typeof(ArgumentNullException))]
    //public void NullPropertyChangingName()
    //{
    //    var derivation = new Derivation(Substitute.For<ILogger<Derivation>>(), "text");
    //    derivation.NullPropertyChangingName();
    //}

    [TestMethod]
    public void PropertyChanges()
    {
        var propertiesChanged = new List<string>();
        var propertiesChanging = new List<string>();
        var logger = Substitute.For<MockLogger<Derivation>>();
        logger.IsEnabled(default).ReturnsForAnyArgs(true);
        var derivation = new Derivation(logger, "text");

        void propertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanging.Count - 1, propertiesChanged.Count);
            Assert.AreEqual(propertyName, propertiesChanging.Last());
            propertiesChanged.Add(propertyName!);
        }

        void propertyChanging(object? sender, PropertyChangingEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanged.Count, propertiesChanged.Count);
            propertiesChanging.Add(propertyName!);
        }

        derivation.PropertyChanged += propertyChanged;
        derivation.PropertyChanging += propertyChanging;

        derivation.Text = "text";
        Assert.AreEqual(0, logger.ReceivedCalls().Count());
        derivation.Text = "other text";
        logger.ReceivedLogTrace("Text property is changing from text to other text");
        logger.ReceivedLogTrace("Raising PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for Text property");
        logger.ClearReceivedCalls();
        derivation.NullableText = "Suprise!";
        logger.ReceivedLogTrace("NullableText property is changing from (null) to Suprise!");
        logger.ReceivedLogTrace("Raising PropertyChanging event for NullableText property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for NullableText property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for NullableText property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for NullableText property");
        logger.ClearReceivedCalls();
        derivation.NullableText = null;
        logger.ReceivedLogTrace("NullableText property is changing from Suprise! to (null)");
        logger.ReceivedLogTrace("Raising PropertyChanging event for NullableText property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for NullableText property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for NullableText property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for NullableText property");
        logger.ClearReceivedCalls();

        derivation.PropertyChanged -= propertyChanged;
        derivation.PropertyChanging -= propertyChanging;
    }

    [TestMethod]
    public void PropertyChangesWithCachedEventArgs()
    {
        var propertiesChanged = new List<string>();
        var propertiesChanging = new List<string>();
        var logger = Substitute.For<MockLogger<Derivation>>();
        logger.IsEnabled(default).ReturnsForAnyArgs(true);
        var derivation = new Derivation(logger, "text");

        void propertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanging.Count - 1, propertiesChanged.Count);
            Assert.AreEqual(propertyName, propertiesChanging.Last());
            propertiesChanged.Add(propertyName!);
        }

        void propertyChanging(object? sender, PropertyChangingEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanged.Count, propertiesChanged.Count);
            propertiesChanging.Add(propertyName!);
        }

        derivation.PropertyChanged += propertyChanged;
        derivation.PropertyChanging += propertyChanging;

        derivation.TextWithCachedEventArgs = "text";
        Assert.AreEqual(0, logger.ReceivedCalls().Count());
        derivation.TextWithCachedEventArgs = "other text";
        logger.ReceivedLogTrace("Text property is changing from text to other text");
        logger.ReceivedLogTrace("Raising PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for Text property");

        derivation.PropertyChanged -= propertyChanged;
        derivation.PropertyChanging -= propertyChanging;
    }

    [TestMethod]
    public void PropertyChangesWithoutInWithCachedEventArgs()
    {
        var propertiesChanged = new List<string>();
        var propertiesChanging = new List<string>();
        var logger = Substitute.For<MockLogger<Derivation>>();
        logger.IsEnabled(default).ReturnsForAnyArgs(true);
        var derivation = new Derivation(logger, "text");

        void propertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanging.Count - 1, propertiesChanged.Count);
            Assert.AreEqual(propertyName, propertiesChanging.Last());
            propertiesChanged.Add(propertyName!);
        }

        void propertyChanging(object? sender, PropertyChangingEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanged.Count, propertiesChanged.Count);
            propertiesChanging.Add(propertyName!);
        }

        derivation.PropertyChanged += propertyChanged;
        derivation.PropertyChanging += propertyChanging;

        derivation.TextWithoutInAndCachedEventArgs = "text";
        Assert.AreEqual(0, logger.ReceivedCalls().Count());
        derivation.TextWithoutInAndCachedEventArgs = "other text";
        logger.ReceivedLogTrace("Text property is changing from text to other text");
        logger.ReceivedLogTrace("Raising PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for Text property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for Text property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for Text property");

        derivation.PropertyChanged -= propertyChanged;
        derivation.PropertyChanging -= propertyChanging;
    }

    [TestMethod]
    public void PropertyChangesWithCachedChangedEventArgsOnly() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithCachedChangedEventArgsOnly = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithCachedChangingEventArgsOnly() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithCachedChangingEventArgsOnly = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithCachedEventArgsAndNullComparer() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithCachedEventArgsAndNullComparer = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithoutInWithCachedChangedEventArgsOnly() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithoutInWithCachedChangedEventArgsOnly = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithoutInWithCachedChangingEventArgsOnly() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithoutInWithCachedChangingEventArgsOnly = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithoutInWithCachedEventArgsAndNullComparer() =>
        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            new Derivation(Substitute.For<ILogger<Derivation>>(), "text")
            {
                TextWithoutInWithCachedEventArgsAndNullComparer = "text"
            };
        });

    [TestMethod]
    public void PropertyChangesWithoutIn()
    {
        var propertiesChanged = new List<string>();
        var propertiesChanging = new List<string>();
        var logger = Substitute.For<MockLogger<Derivation>>();
        logger.IsEnabled(default).ReturnsForAnyArgs(true);
        var derivation = new Derivation(logger, "text");

        void propertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanging.Count - 1, propertiesChanged.Count);
            Assert.AreEqual(propertyName, propertiesChanging.Last());
            propertiesChanged.Add(propertyName!);
        }

        void propertyChanging(object? sender, PropertyChangingEventArgs e)
        {
            var propertyName = e.PropertyName;
            Assert.IsNotNull(propertyName);
            Assert.AreEqual(propertiesChanged.Count, propertiesChanged.Count);
            propertiesChanging.Add(propertyName!);
        }

        derivation.PropertyChanged += propertyChanged;
        derivation.PropertyChanging += propertyChanging;

        derivation.TextWithoutIn = "text";
        Assert.AreEqual(0, logger.ReceivedCalls().Count());
        derivation.TextWithoutIn = "other text";
        logger.ReceivedLogTrace("TextWithoutIn property is changing from text to other text");
        logger.ReceivedLogTrace("Raising PropertyChanging event for TextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for TextWithoutIn property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for TextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for TextWithoutIn property");
        logger.ClearReceivedCalls();
        derivation.NullableTextWithoutIn = "Suprise!";
        logger.ReceivedLogTrace("NullableTextWithoutIn property is changing from (null) to Suprise!");
        logger.ReceivedLogTrace("Raising PropertyChanging event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for NullableTextWithoutIn property");
        logger.ClearReceivedCalls();
        derivation.NullableTextWithoutIn = null;
        logger.ReceivedLogTrace("NullableTextWithoutIn property is changing from Suprise! to (null)");
        logger.ReceivedLogTrace("Raising PropertyChanging event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanging event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raising PropertyChanged event for NullableTextWithoutIn property");
        logger.ReceivedLogTrace("Raised PropertyChanged event for NullableTextWithoutIn property");
        logger.ClearReceivedCalls();

        derivation.PropertyChanged -= propertyChanged;
        derivation.PropertyChanging -= propertyChanging;
    }

    public sealed class Tally :
        Components.DynamicPropertyChangeNotifier
    {
        static readonly PropertyChangedEventArgs propertyChangedEventArgs = new(nameof(Count));
        static readonly PropertyChangingEventArgs propertyChangingEventArgs = new(nameof(Count));

        int count;

        public int Count
        {
            get => count;
            set => SetBackedProperty(ref count, in value);
        }

        public int CountWithCachedEventArgs
        {
            get => count;
            set => SetBackedProperty(ref count, in value, propertyChangingEventArgs, propertyChangedEventArgs);
        }

        public int CountWithoutIn
        {
            get => count;
            set => SetBackedProperty(ref count, value);
        }

        public int CountWithoutInAndCachedEventArgs
        {
            get => count;
            set => SetBackedProperty(ref count, value, propertyChangingEventArgs, propertyChangedEventArgs);
        }
    }

    [TestMethod]
    [DataRow(nameof(Tally.Count))]
    [DataRow(nameof(Tally.CountWithCachedEventArgs))]
    [DataRow(nameof(Tally.CountWithoutIn))]
    [DataRow(nameof(Tally.CountWithoutInAndCachedEventArgs))]
    public void AHandlerAddedWhileAPropertyIsSetIsRaisedForTheChangeOrReadsTheNewValue(string property)
    {
        Action<Tally, int> write = property switch
        {
            nameof(Tally.CountWithCachedEventArgs) => (tally, count) => tally.CountWithCachedEventArgs = count,
            nameof(Tally.CountWithoutIn) => (tally, count) => tally.CountWithoutIn = count,
            nameof(Tally.CountWithoutInAndCachedEventArgs) => (tally, count) => tally.CountWithoutInAndCachedEventArgs = count,
            _ => (tally, count) => tally.Count = count
        };
        var tallies = new Tally[64];
        for (var i = 0; i < tallies.Length; ++i)
            tallies[i] = new();
        Assert.AreEqual(0, HandlersAddedDuringChanges.Missed(tallies, tally => tally.Count, write), "a property changed after a handler was added and the property read, and the handler was not raised for it");
    }
}
