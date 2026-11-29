using FluentAssertions;
using MiniInvoice.Domain.Approvals;

namespace MiniInvoice.UnitTests.Domain;

public class ApprovalRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid Maker = Guid.NewGuid();
    private static readonly Guid Checker = Guid.NewGuid();

    private static ApprovalRequest VoidRequest() =>
        new(ApprovalKind.VoidInvoice, Guid.NewGuid(), "INV-202611-0001", null, "wrong customer", Maker, "Maker", Now);

    [Fact]
    public void Another_person_approves_once()
    {
        var request = VoidRequest();

        request.Approve(Checker, "Checker", "ok", null, Now.AddMinutes(5));

        request.Status.Should().Be(ApprovalStatus.Approved);
        request.DecidedByName.Should().Be("Checker");
        request.Invoking(r => r.Approve(Checker, "Checker", null, null, Now)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Requester_cannot_approve_own_request()
    {
        var request = VoidRequest();

        request.Invoking(r => r.Approve(Maker, "Maker", null, null, Now)).Should().Throw<SelfApprovalException>();
        request.Status.Should().Be(ApprovalStatus.Pending);
    }

    [Fact]
    public void Rejecting_needs_a_reason()
    {
        var request = VoidRequest();

        request.Invoking(r => r.Reject(Checker, "Checker", " ", Now)).Should().Throw<ArgumentException>();
        request.Reject(Checker, "Checker", "not justified", Now);
        request.Status.Should().Be(ApprovalStatus.Rejected);
    }

    [Fact]
    public void Credit_note_request_needs_a_positive_amount()
    {
        var act = () => new ApprovalRequest(ApprovalKind.CreditNote, Guid.NewGuid(), "INV-1", null, "x", Maker, "Maker", Now);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
