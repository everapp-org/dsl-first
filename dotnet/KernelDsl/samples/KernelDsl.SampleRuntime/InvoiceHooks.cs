namespace Everapp.Generated.Billing;

/// <summary>
/// Hand-written partial companion to the compiler-generated <see cref="Invoice"/>
/// (derived directly from <c>examples/kernel-dsl-v1.3/invoice.dsl</c> via <c>KernelDslIncrementalGenerator</c>).
/// </summary>
public sealed partial class Invoice
{
    private readonly List<string> _history = new();

    public IReadOnlyList<string> History => _history;

    public int CustomerNotificationCount { get; private set; }

    partial void OnDoNotifyCustomer() => CustomerNotificationCount++;

    partial void OnTransitioned(string trigger, InvoiceState fromState, InvoiceState toState) =>
        _history.Add($"{trigger}:{fromState}->{toState}");
}
