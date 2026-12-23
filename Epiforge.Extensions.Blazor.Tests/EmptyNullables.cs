namespace Epiforge.Extensions.Blazor.Tests;

/// <summary>
/// A chain of members read through a nullable holding no value gives what it gives in compiled code and is followed as the nullable is filled and emptied, while a chain read through a null reference still cannot be resolved
/// </summary>
[TestClass]
public class EmptyNullables
{
    public sealed class Order :
        Notifier
    {
        Order? next;
        DateTime? shipped;

        public Order? Next
        {
            get => next;
            set => Set(ref next, value);
        }

        public Point? Position { get; set; }

        public DateTime? Shipped
        {
            get => shipped;
            set => Set(ref shipped, value);
        }
    }

    sealed class Holder
    {
        public Order? Order { get; set; }
    }

    static readonly DateTime day = new(2020, 1, 2);

    [TestMethod]
    public void WhetherThereIsAValueIsReadAndFollowed()
    {
        var (manager, component) = Managers.CreateInitialized();
        var order = new Order();
        Assert.IsFalse(manager.Observed(() => order.Shipped.HasValue));
        Assert.AreEqual(1, order.PropertyChangedSubscribers);
        order.Shipped = day;
        Assert.AreEqual(1, component.StateHasChangedCalls);
        Assert.IsTrue(manager.Observed(() => order.Shipped.HasValue));
        manager.NotifyCycleEnded();
        order.Shipped = null;
        Assert.AreEqual(2, component.StateHasChangedCalls);
        Assert.IsFalse(manager.Observed(() => order.Shipped.HasValue));
        manager.NotifyCycleEnded();
        Assert.AreEqual(1, order.PropertyChangedSubscribers);
        order.Shipped = day;
        Assert.AreEqual(3, component.StateHasChangedCalls);
        manager.NotifyCycleEnded();
        Assert.AreEqual(0, order.PropertyChangedSubscribers);
    }

    [TestMethod]
    public void WhetherThereIsAValueIsReadThroughAnotherObject()
    {
        var (manager, component) = Managers.CreateInitialized();
        var order = new Order { Next = new Order() };
        Assert.IsFalse(manager.Observed(() => order.Next.Shipped.HasValue));
        order.Next.Shipped = day;
        Assert.AreEqual(1, component.StateHasChangedCalls);
        Assert.IsTrue(manager.Observed(() => order.Next.Shipped.HasValue));
        order.Next = new Order();
        Assert.IsFalse(manager.Observed(() => order.Next.Shipped.HasValue));
    }

    [TestMethod]
    public void TheValueWhichIsNotThereThrowsAsInCompiledCodeAndIsFollowed()
    {
        var (manager, component) = Managers.CreateInitialized();
        var order = new Order();
        Assert.ThrowsException<InvalidOperationException>(() => manager.Observed(() => order.Shipped!.Value));
        Assert.ThrowsException<InvalidOperationException>(() => manager.Observed(() => order.Shipped!.Value.Year));
        Assert.ThrowsException<InvalidOperationException>(() => manager.Observed(() => order.Position!.Value.X));
        order.Shipped = day;
        Assert.AreEqual(1, component.StateHasChangedCalls);
        Assert.AreEqual(day, manager.Observed(() => order.Shipped!.Value));
        Assert.AreEqual(2020, manager.Observed(() => order.Shipped!.Value.Year));
    }

    [TestMethod]
    public void ACapturedNullableIsRead()
    {
        var (manager, _) = Managers.CreateInitialized();
        DateTime? captured = null;
        Assert.IsFalse(manager.Observed(() => captured.HasValue));
        Assert.IsFalse(manager.ObservedCollection(() => captured.HasValue));
        Assert.IsFalse(manager.Binding(() => captured.HasValue).Value);
        Assert.ThrowsException<InvalidOperationException>(() => manager.Observed(() => captured!.Value));
        Assert.ThrowsException<InvalidOperationException>(() => manager.Observed(() => captured!.Value.Year));
        captured = day;
        Assert.IsTrue(manager.Observed(() => captured.HasValue));
        Assert.AreEqual(day, manager.Observed(() => captured!.Value));
        manager.NotifyCycleEnded();
    }

    [TestMethod]
    public void ABindingReadsWhetherThereIsAValue()
    {
        var (manager, _) = Managers.CreateInitialized();
        var order = new Order();
        var binding = manager.Binding(() => order.Shipped.HasValue);
        Assert.IsFalse(binding.Value);
        order.Shipped = day;
        Assert.IsTrue(binding.Value);
        var year = manager.Binding(() => order.Shipped!.Value.Year);
        Assert.AreEqual(2020, year.Value);
        order.Shipped = null;
        Assert.IsFalse(binding.Value);
        Assert.ThrowsException<InvalidOperationException>(() => year.Value);
        Assert.ThrowsException<InvalidOperationException>(() => binding.Value = true);
    }

    [TestMethod]
    public void ANullReferenceStillCannotBeResolved()
    {
        var (manager, _) = Managers.CreateInitialized();
        var order = new Order { Next = new Order() };
        var holder = new Holder();
        Assert.ThrowsException<ArgumentException>(() => manager.Observed(() => holder.Order!.Shipped.HasValue));
        Assert.ThrowsException<ArgumentException>(() => manager.Observed(() => order.Next.Next!.Shipped.HasValue));
        var binding = manager.Binding(() => order.Next!.Shipped.HasValue);
        order.Next = null;
        Assert.ThrowsException<NullReferenceException>(() => binding.Value);
    }
}
