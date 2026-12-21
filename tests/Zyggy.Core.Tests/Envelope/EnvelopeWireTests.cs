using Zyggy.Core.Envelope;

namespace Zyggy.Core.Tests.Envelope;

public sealed class EnvelopeWireTests
{
    public static TheoryData<EnvelopeType, string> Types => new()
    {
        { EnvelopeType.Job, "job" },
        { EnvelopeType.Report, "report" },
        { EnvelopeType.Context, "context" },
        { EnvelopeType.Item, "item" },
        { EnvelopeType.Status, "status" },
        { EnvelopeType.Question, "question" },
        { EnvelopeType.Decision, "decision" },
        { EnvelopeType.Mandate, "mandate" },

        // Spec 61 AC-12: the withdrawal of a claimed job.
        { EnvelopeType.Withdrawal, "withdrawal" },

        // Spec 65 AC-22: the live record of a running job.
        { EnvelopeType.Progress, "progress" },
    };

    public static TheoryData<EnvelopePriority, string> Priorities => new()
    {
        { EnvelopePriority.Low, "low" },
        { EnvelopePriority.Normal, "normal" },
        { EnvelopePriority.High, "high" },
    };

    public static TheoryData<ReportStatus, string> Statuses => new()
    {
        { ReportStatus.Done, "done" },
        { ReportStatus.Failed, "failed" },
        { ReportStatus.Timeout, "timeout" },
        { ReportStatus.Rejected, "rejected" },
    };

    public static TheoryData<ContextScopeKind, string> ScopeKinds => new()
    {
        { ContextScopeKind.Project, "project" },
        { ContextScopeKind.Machine, "machine" },
        { ContextScopeKind.General, "general" },
    };

    public static TheoryData<EnvelopeRejectionReason, string> Reasons => new()
    {
        { EnvelopeRejectionReason.Malformed, "malformed" },
        { EnvelopeRejectionReason.TenantMismatch, "tenant_mismatch" },
        { EnvelopeRejectionReason.SchemaUnsupported, "schema_unsupported" },
        { EnvelopeRejectionReason.KeyIdTenantMismatch, "key_id_tenant_mismatch" },
        { EnvelopeRejectionReason.MissingField, "missing_field" },
        { EnvelopeRejectionReason.InvalidField, "invalid_field" },
        { EnvelopeRejectionReason.MissingSignature, "missing_signature" },
        { EnvelopeRejectionReason.UnknownKey, "unknown_key" },
        { EnvelopeRejectionReason.InvalidSignature, "invalid_signature" },
        { EnvelopeRejectionReason.WrongRecipient, "wrong_recipient" },
        { EnvelopeRejectionReason.MandateInvalid, "mandate_invalid" },
    };

    [Theory]
    [MemberData(nameof(Types))]
    public void ToWire_EnvelopeType_ReturnsSnakeCase(EnvelopeType member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out EnvelopeType back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
    }

    [Theory]
    [MemberData(nameof(Priorities))]
    public void ToWire_EnvelopePriority_ReturnsSnakeCase(EnvelopePriority member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out EnvelopePriority back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public void ToWire_ReportStatus_ReturnsSnakeCase(ReportStatus member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out ReportStatus back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
    }

    [Theory]
    [MemberData(nameof(ScopeKinds))]
    public void ToWire_ContextScopeKind_ReturnsSnakeCase(ContextScopeKind member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out ContextScopeKind back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
    }

    [Theory]
    [MemberData(nameof(Reasons))]
    public void ToWire_EnvelopeRejectionReason_ReturnsSnakeCase(EnvelopeRejectionReason member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out EnvelopeRejectionReason back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
    }

    [Theory]
    [InlineData("Job")]
    [InlineData("DONE")]
    [InlineData("")]
    public void TryFromWire_Unknown_ReturnsFalse(string wire)
    {
        // Act
        bool[] results =
        [
            EnvelopeWire.TryFromWire(wire, out EnvelopeType _),
            EnvelopeWire.TryFromWire(wire, out EnvelopePriority _),
            EnvelopeWire.TryFromWire(wire, out ReportStatus _),
            EnvelopeWire.TryFromWire(wire, out ContextScopeKind _),
            EnvelopeWire.TryFromWire(wire, out EnvelopeRejectionReason _),
        ];

        // Assert
        results.Should().AllBeEquivalentTo(false);
    }

    [Fact]
    public void ToWire_WrongRecipient_IsWrongRecipient()
    {
        // Act: spec 04 ex-OQ1 — the tenth rejection reason, appended last so 03's values are unchanged
        string text = EnvelopeWire.ToWire(EnvelopeRejectionReason.WrongRecipient);

        // Assert
        text.Should().Be("wrong_recipient");
        ((int)EnvelopeRejectionReason.WrongRecipient).Should().Be(9);
    }

    [Fact]
    public void TryFromWire_wrong_recipient_RoundTrips()
    {
        // Act
        bool ok = EnvelopeWire.TryFromWire("wrong_recipient", out EnvelopeRejectionReason back);

        // Assert
        ok.Should().BeTrue();
        back.Should().Be(EnvelopeRejectionReason.WrongRecipient);
    }

    [Fact]
    public void EnvelopeType_Item_WireIsItem()
    {
        // Act: spec 41 — the fourth type, appended last so the earlier members keep their values
        string text = EnvelopeWire.ToWire(EnvelopeType.Item);

        // Assert
        text.Should().Be("item");
        ((int)EnvelopeType.Item).Should().Be(3);
    }

    [Theory]
    [InlineData(ItemRoute.Bus, "bus")]
    [InlineData(ItemRoute.OneDrive, "onedrive")]
    public void ItemRoute_EveryMember_WireAndBack(ItemRoute member, string wire)
    {
        // Act
        string text = EnvelopeWire.ToWire(member);
        bool ok = EnvelopeWire.TryFromWire(wire, out ItemRoute back);

        // Assert
        text.Should().Be(wire);
        ok.Should().BeTrue();
        back.Should().Be(member);
        Enum.GetValues<ItemRoute>().Should().HaveCount(2);
        EnvelopeWire.TryFromWire("OneDrive", out ItemRoute _).Should().BeFalse();
    }

    // Spec 64 Behavior 3: every mandate job kind, review included, has its wire string both ways; nothing else maps to review.
    [Theory]
    [InlineData(MandateJobKind.Brief, "brief")]
    [InlineData(MandateJobKind.Build, "build")]
    [InlineData(MandateJobKind.Verify, "verify")]
    [InlineData(MandateJobKind.Correct, "correct")]
    [InlineData(MandateJobKind.Merge, "merge")]
    [InlineData(MandateJobKind.Release, "release")]
    [InlineData(MandateJobKind.Deploy, "deploy")]
    [InlineData(MandateJobKind.Review, "review")]
    [InlineData(MandateJobKind.Prove, "prove")] // spec 70 slice 2
    public void MandateJobKind_EveryMember_WireAndBack(MandateJobKind member, string wire)
    {
        // Act
        (string Text, bool Ok, MandateJobKind Back) result = (EnvelopeWire.ToWire(member), EnvelopeWire.TryFromWire(wire, out MandateJobKind back), back);

        // Assert
        result.Should().Be((wire, true, member));
        Enum.GetValues<MandateJobKind>().Should().HaveCount(9);
        EnvelopeWire.TryFromWire("Review", out MandateJobKind _).Should().BeFalse();
    }

    [Fact]
    public void EveryMember_HasATestRow()
    {
        // Assert
        Reasons.Count.Should().Be(11);
        Types.Count.Should().Be(Enum.GetValues<EnvelopeType>().Length);
        Priorities.Count.Should().Be(Enum.GetValues<EnvelopePriority>().Length);
        Statuses.Count.Should().Be(Enum.GetValues<ReportStatus>().Length);
        ScopeKinds.Count.Should().Be(Enum.GetValues<ContextScopeKind>().Length);
        Reasons.Count.Should().Be(Enum.GetValues<EnvelopeRejectionReason>().Length);
    }
}
