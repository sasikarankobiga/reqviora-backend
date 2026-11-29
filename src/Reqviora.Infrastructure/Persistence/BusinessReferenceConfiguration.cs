using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Reqviora.Domain.Entities;

namespace Reqviora.Infrastructure.Persistence;

internal static class BusinessReferenceConfiguration
{
    private static readonly (Type Entity, string Prefix)[] References =
    [
        (typeof(User), "USR"),
        (typeof(Project), "PRJ"),
        (typeof(Requirement), "REQ"),
        (typeof(Feature), "FTR"),
        (typeof(Screen), "SCR"),
        (typeof(ProjectDocument), "DOC"),
        (typeof(AiJob), "AIJ"),
        (typeof(ProjectPaymentOrder), "PAY"),
        (typeof(PaymentOrder), "PAY"),
        (typeof(PaymentTransaction), "TXN"),
        (typeof(AuditEvent), "AUD"),
        (typeof(PaymentAuditRecord), "AUD"),
        (typeof(ExportRecord), "EXP"),
        (typeof(DesignDraftVersion), "VER"),
        (typeof(ApprovedRevision), "VER"),
        (typeof(ProjectInvitation), "INV"),
        (typeof(Workspace), "WSP"),
        (typeof(VoiceTranscript), "VTR"),
        (typeof(Blueprint), "BLP"),
        (typeof(Approval), "APR"),
        (typeof(ValidationRun), "VAL"),
        (typeof(PaymentRefund), "RFD"),
        (typeof(ExportJobDiagnostic), "EXJ"),
    ];

    public static void Configure(ModelBuilder model, bool postgres, bool sqlServer)
    {
        foreach (var (type, prefix) in References)
        {
            var entity = model.Entity(type);
            const string reference = nameof(IBusinessReference.ReferenceId);
            if (!postgres && !sqlServer)
            {
                // Native suites exercise reference generation on the supported providers.
                entity.Ignore(reference);
                continue;
            }

            var sequence = $"BusinessReference{prefix}";
            model.HasSequence<long>(sequence).StartsAt(1).IncrementsBy(1);
            var number = entity.Property<long>("ReferenceNumber")
                .HasDefaultValueSql(sqlServer ? $"NEXT VALUE FOR [{sequence}]" : $"nextval('\"{sequence}\"')");
            number.Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            number.Metadata.SetAfterSaveBehavior(PropertySaveBehavior.Throw);

            var digits = sqlServer ? "CONVERT(varchar(19), [ReferenceNumber])" : "\"ReferenceNumber\"::text";
            var expression = sqlServer
                ? $"CONVERT(varchar(23), '{prefix}-' + RIGHT('000000' + {digits}, CASE WHEN [ReferenceNumber] < 1000000 THEN 6 ELSE LEN({digits}) END))"
                : $"'{prefix}-' || lpad({digits}, greatest(6, length({digits})), '0')";
            entity.Property<string>(reference).HasMaxLength(23).IsUnicode(false).IsRequired()
                .HasComputedColumnSql(expression, stored: true);
            entity.HasIndex(reference).IsUnique();
            entity.ToTable(table =>
            {
                var column = sqlServer ? "[ReferenceNumber]" : "\"ReferenceNumber\"";
                table.HasCheckConstraint($"CK_{type.Name}_ReferenceNumber", $"{column} > 0");
                if (sqlServer)
                    table.UseSqlOutputClause(false);
            });
        }
    }
}
