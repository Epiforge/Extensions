namespace Epiforge.Extensions.Expressions.Tests.Observable;

[TestClass]
[DoNotParallelize]
public class DefectsMeetingInAnAnnouncement
{
    public sealed class Cell :
        INotifyPropertyChanged
    {
        int value;

        public int Value
        {
            get => value;
            set
            {
                this.value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed class InjectedDefect(string step) :
        Exception($"a defect injected as the announcement's {step} step began");

    static readonly FieldInfo announcingSeam = typeof(ExpressionObserverOptions).Assembly.GetType("Epiforge.Extensions.Expressions.Observable.ObservationSeams")!.GetField("Announcing", BindingFlags.Static | BindingFlags.NonPublic)!;

    [TestCleanup]
    public void Cleanup() =>
        announcingSeam.SetValue(null, null);

    static Exception? Caught(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    /// <summary>
    /// Two defects met in one announcement of a consumer's observation are each reported once on its expression observer, naming it, and the change which caused the announcement throws nothing (R2-4, group E: the announcer's route)
    /// </summary>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TwoDefectsMetInOneAnnouncementAreEachReported(bool useDirectSubscription)
    {
        var observer = ExpressionObserverHelpers.Create(useDirectSubscription);
        var reports = new List<ExpressionObserverUnhandledExceptionEventArgs>();
        observer.UnhandledException += (_, e) =>
        {
            reports.Add(e);
            e.Handled = true;
        };
        var cell = new Cell { Value = 1 };
        using var observation = observer.Observe(c => c.Value + 1, cell);
        var injected = new List<InjectedDefect>();
        announcingSeam.SetValue(null, (Action<object, string>)((announcer, step) =>
        {
            if (!ReferenceEquals(announcer, observation))
                return;
            var defect = new InjectedDefect(step);
            injected.Add(defect);
            throw defect;
        }));
        var thrown = Caught(() => cell.Value = 2);
        announcingSeam.SetValue(null, null);
        Assert.IsNull(thrown, $"the change threw {thrown}");
        Assert.AreEqual(2, injected.Count, "the announcement did not run both steps, so this row does not try what it is for");
        foreach (var defect in injected)
            Assert.AreEqual(1, reports.Count(report => ReferenceEquals(report.Exception, defect) && ReferenceEquals(report.Observation, observation)), $"{defect.Message} was reported {reports.Count(report => ReferenceEquals(report.Exception, defect))} times; the reports were {string.Join(" | ", reports.Select(report => $"{report.Kind}: {report.Exception.Message}"))}");
    }
}
