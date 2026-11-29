using FluentAssertions;
using MiniInvoice.Domain.Documents;

namespace MiniInvoice.UnitTests.Domain;

public class DocumentSequenceTests
{
    [Fact]
    public void New_sequence_starts_at_zero()
    {
        var sequence = new DocumentSequence(DocumentType.Invoice, "202611");

        sequence.LastNumber.Should().Be(0);
        sequence.Period.Should().Be("202611");
    }

    [Theory]
    [InlineData("")]
    [InlineData("2026")]
    [InlineData("2026-11")]
    [InlineData("20261A")]
    [InlineData("2026111")]
    public void Rejects_period_not_in_yyyyMM_format(string period)
    {
        var act = () => new DocumentSequence(DocumentType.Invoice, period);

        act.Should().Throw<ArgumentException>().WithParameterName("period");
    }
}
