using Everapp.Generated.Billing;
using Everapp.Generated.Devices;
using Everapp.Generated.Tot;
using Xunit;

namespace Everapp.KernelDsl.Tests;

/// <summary>
/// Runtime behavioral verification of the real C# 13 types generated at compile time by
/// <c>KernelDslIncrementalGenerator</c> from <c>examples/kernel-dsl-v1.3/{invoice,device,ikc4_tot}.dsl</c>.
/// </summary>
public sealed class GeneratedRuntimeBehaviorTests
{
    [Fact]
    public void InvoiceLifecycleGuardsEventsHooksAndFinalStatesWork()
    {
        var invoice = new Invoice();
        Assert.Equal(InvoiceState.Draft, invoice.State);
        Assert.Equal("draft", invoice.State.ToWireValue());
        Assert.True(InvoiceStateExtensions.TryParseWireValue("paid", out InvoiceState parsedPaid));
        Assert.Equal(InvoiceState.Paid, parsedPaid);

        // Draft -> Sent
        Assert.Equal(InvoiceState.Sent, invoice.Send());
        Assert.Contains(invoice.EmittedEvents, e => e is InvoiceSent);

        // Sent -> Paid with guard FALSE falls back to `else Sent` and does NOT emit InvoicePaid (preserving `amount` param)
        invoice.GuardPaymentCoversTotal = () => false;
        Assert.Equal(InvoiceState.Sent, invoice.ReceivePayment(amount: 10m));
        Assert.DoesNotContain(invoice.EmittedEvents, e => e is InvoicePaid);

        // Sent -> Paid with guard TRUE transitions to Paid and emits InvoicePaid
        invoice.GuardPaymentCoversTotal = () => true;
        Assert.Equal(InvoiceState.Paid, invoice.ReceivePayment(amount: 100m));
        Assert.Contains(invoice.EmittedEvents, e => e is InvoicePaid);

        // Final state Paid refuses all triggers (including wildcard `cancel`)
        Assert.True(InvoiceState.Paid.IsFinal());
        Assert.Throws<InvalidOperationException>(() => invoice.Cancel());
        Assert.Throws<InvalidOperationException>(() => invoice.Send());

        // Wildcard cancel from Draft fires partial `OnDoNotifyCustomer` hook + emits InvoiceVoided
        var cancelled = new Invoice();
        Assert.Equal(InvoiceState.Void, cancelled.Cancel());
        Assert.Equal(1, cancelled.CustomerNotificationCount);
        Assert.Contains(cancelled.EmittedEvents, e => e is InvoiceVoided);
        Assert.Equal(new[] { "cancel:Draft->Void" }, cancelled.History);
        Assert.Throws<InvalidOperationException>(() => cancelled.Send());
    }

    [Fact]
    public void DoorWireValuesMultiTargetReportAndWildcardOverrideWork()
    {
        var door = new Door();
        Assert.Equal(LockStatus.Unknown, door.LockStatus);
        Assert.Null(LockStatus.Unknown.ToWireValue());
        Assert.True(LockStatusExtensions.TryParseWireValue(null, out LockStatus parsedNone));
        Assert.Equal(LockStatus.Unknown, parsedNone);
        Assert.Equal("forced-open", LockStatus.ForcedOpen.ToWireValue());

        // Multi-target `report`: Unknown -> Locked (passes required `value` trigger arg)
        Assert.Equal(LockStatus.Locked, door.Report(LockStatus.Locked, value: "locked"));

        // Locked -> ForcedOpen emits DoorForced
        Assert.Equal(LockStatus.ForcedOpen, door.SensorOpen());
        Assert.Contains(door.EmittedEvents, e => e is DoorForced);

        // Wildcard override: ForcedOpen -> Unknown on reset REQUIRES alarm_is_acknowledged
        door.GuardAlarmIsAcknowledged = () => false;
        Assert.Throws<InvalidOperationException>(() => door.Reset());
        Assert.Equal(LockStatus.ForcedOpen, door.LockStatus);

        door.GuardAlarmIsAcknowledged = () => true;
        Assert.Equal(LockStatus.Unknown, door.Reset());
    }

    [Fact]
    public void Ikc4TotGeneratedStateMachinesMatchNinetyNineExpandedTransitions()
    {
        Assert.Equal(90, TotTurn.TransitionTable.Count);
        Assert.Equal(9, EpicReview.TransitionTable.Count);

        var turn = new TotTurn();
        Assert.Equal(TurnStatus.Unset, turn.Status);
        Assert.Null(TurnStatus.Unset.ToWireValue());
        Assert.Equal("main-line", TurnStatus.MainLine.ToWireValue());

        turn.GuardEpicAllowsPending = () => false;
        Assert.Throws<InvalidOperationException>(() => turn.AddTurn(TurnStatus.Pending, status: "pending"));

        turn.GuardEpicAllowsPending = () => true;
        Assert.Equal(TurnStatus.Pending, turn.AddTurn(TurnStatus.Pending, status: "pending"));

        int demotions = 0;
        turn.ActionDemoteSiblingMainLine = () => demotions++;
        Assert.Equal(TurnStatus.MainLine, turn.AppendReply(TurnStatus.MainLine, status: "main-line"));
        Assert.Equal(1, demotions);

        var epic = new EpicReview();
        Assert.Equal(ReviewState.None, epic.RequestState);
        Assert.Equal(ReviewState.Requested, epic.RequestReview());
        epic.GuardClaimsRequest = () => true;
        Assert.Equal(ReviewState.Running, epic.SetNodeMeta(status: "running"));
        epic.GuardNoRequestWaits = () => false;
        Assert.Equal(ReviewState.Requested, epic.WriteReview());
    }
}
