using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reqviora.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessReferences : Migration
    {
        private static readonly string[] ReferencedTables =
        [
            "AiJobs", "Approvals", "ApprovedRevisions", "AuditEvents",
            "Blueprints", "DesignDraftVersions", "ExportJobDiagnostics", "ExportRecords",
            "Features", "PaymentAuditRecords", "PaymentOrders", "PaymentRefunds",
            "PaymentTransactions", "ProjectDocuments", "ProjectInvitations", "ProjectPaymentOrders",
            "Projects", "Requirements", "Screens", "Users",
            "ValidationRuns", "VoiceTranscripts", "Workspaces",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateSequence(
                name: "BusinessReferenceAIJ");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceAPR");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceAUD");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceBLP");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceDOC");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceEXJ");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceEXP");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceFTR");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceINV");

            migrationBuilder.CreateSequence(
                name: "BusinessReferencePAY");

            migrationBuilder.CreateSequence(
                name: "BusinessReferencePRJ");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceREQ");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceRFD");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceSCR");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceTXN");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceUSR");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceVAL");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceVER");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceVTR");

            migrationBuilder.CreateSequence(
                name: "BusinessReferenceWSP");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Workspaces",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceWSP\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "VoiceTranscripts",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceVTR\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ValidationRuns",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceVAL\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Users",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceUSR\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Screens",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceSCR\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Requirements",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceREQ\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Projects",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferencePRJ\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ProjectPaymentOrders",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferencePAY\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ProjectInvitations",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceINV\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ProjectDocuments",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceDOC\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "PaymentTransactions",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceTXN\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "PaymentRefunds",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceRFD\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "PaymentOrders",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferencePAY\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "PaymentAuditRecords",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceAUD\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Features",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceFTR\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ExportRecords",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceEXP\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ExportJobDiagnostics",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceEXJ\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "DesignDraftVersions",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceVER\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Blueprints",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceBLP\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "AuditEvents",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceAUD\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "ApprovedRevisions",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceVER\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "Approvals",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceAPR\"')");

            migrationBuilder.AddColumn<long>(
                name: "ReferenceNumber",
                table: "AiJobs",
                type: "bigint",
                nullable: false,
                defaultValueSql: "nextval('\"BusinessReferenceAIJ\"')");

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Workspaces",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'WSP-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "VoiceTranscripts",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'VTR-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ValidationRuns",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'VAL-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Users",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'USR-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Screens",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'SCR-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Requirements",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'REQ-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Projects",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'PRJ-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ProjectPaymentOrders",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'PAY-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ProjectInvitations",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'INV-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ProjectDocuments",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'DOC-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "PaymentTransactions",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'TXN-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "PaymentRefunds",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'RFD-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "PaymentOrders",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'PAY-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "PaymentAuditRecords",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'AUD-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Features",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'FTR-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ExportRecords",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'EXP-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ExportJobDiagnostics",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'EXJ-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "DesignDraftVersions",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'VER-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Blueprints",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'BLP-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "AuditEvents",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'AUD-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "ApprovedRevisions",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'VER-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "Approvals",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'APR-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferenceId",
                table: "AiJobs",
                type: "character varying(23)",
                unicode: false,
                maxLength: 23,
                nullable: false,
                computedColumnSql: "'AIJ-' || lpad(\"ReferenceNumber\"::text, greatest(6, length(\"ReferenceNumber\"::text)), '0')",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_ReferenceId",
                table: "Workspaces",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Workspace_ReferenceNumber",
                table: "Workspaces",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_VoiceTranscripts_ReferenceId",
                table: "VoiceTranscripts",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_VoiceTranscript_ReferenceNumber",
                table: "VoiceTranscripts",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ValidationRuns_ReferenceId",
                table: "ValidationRuns",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ValidationRun_ReferenceNumber",
                table: "ValidationRuns",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Users_ReferenceId",
                table: "Users",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_User_ReferenceNumber",
                table: "Users",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Screens_ReferenceId",
                table: "Screens",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Screen_ReferenceNumber",
                table: "Screens",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Requirements_ReferenceId",
                table: "Requirements",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Requirement_ReferenceNumber",
                table: "Requirements",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Projects_ReferenceId",
                table: "Projects",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Project_ReferenceNumber",
                table: "Projects",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectPaymentOrders_ReferenceId",
                table: "ProjectPaymentOrders",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProjectPaymentOrder_ReferenceNumber",
                table: "ProjectPaymentOrders",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectInvitations_ReferenceId",
                table: "ProjectInvitations",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProjectInvitation_ReferenceNumber",
                table: "ProjectInvitations",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDocuments_ReferenceId",
                table: "ProjectDocuments",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProjectDocument_ReferenceNumber",
                table: "ProjectDocuments",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentTransactions_ReferenceId",
                table: "PaymentTransactions",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentTransaction_ReferenceNumber",
                table: "PaymentTransactions",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_ReferenceId",
                table: "PaymentRefunds",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentRefund_ReferenceNumber",
                table: "PaymentRefunds",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentOrders_ReferenceId",
                table: "PaymentOrders",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentOrder_ReferenceNumber",
                table: "PaymentOrders",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAuditRecords_ReferenceId",
                table: "PaymentAuditRecords",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentAuditRecord_ReferenceNumber",
                table: "PaymentAuditRecords",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Features_ReferenceId",
                table: "Features",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Feature_ReferenceNumber",
                table: "Features",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ExportRecords_ReferenceId",
                table: "ExportRecords",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExportRecord_ReferenceNumber",
                table: "ExportRecords",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ExportJobDiagnostics_ReferenceId",
                table: "ExportJobDiagnostics",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExportJobDiagnostic_ReferenceNumber",
                table: "ExportJobDiagnostics",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_DesignDraftVersions_ReferenceId",
                table: "DesignDraftVersions",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DesignDraftVersion_ReferenceNumber",
                table: "DesignDraftVersions",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Blueprints_ReferenceId",
                table: "Blueprints",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Blueprint_ReferenceNumber",
                table: "Blueprints",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvents_ReferenceId",
                table: "AuditEvents",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AuditEvent_ReferenceNumber",
                table: "AuditEvents",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_ApprovedRevisions_ReferenceId",
                table: "ApprovedRevisions",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ApprovedRevision_ReferenceNumber",
                table: "ApprovedRevisions",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_Approvals_ReferenceId",
                table: "Approvals",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Approval_ReferenceNumber",
                table: "Approvals",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.CreateIndex(
                name: "IX_AiJobs_ReferenceId",
                table: "AiJobs",
                column: "ReferenceId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AiJob_ReferenceNumber",
                table: "AiJobs",
                sql: "\"ReferenceNumber\" > 0");

            migrationBuilder.Sql("""
                CREATE FUNCTION public.reqviora_preserve_business_reference()
                RETURNS trigger LANGUAGE plpgsql
                SET search_path = pg_catalog
                AS $$
                BEGIN
                    IF NEW."ReferenceNumber" IS DISTINCT FROM OLD."ReferenceNumber" THEN
                        RAISE EXCEPTION 'A business reference cannot be changed' USING ERRCODE = '23514';
                    END IF;
                    RETURN NEW;
                END;
                $$;
                """).Annotation(ReqvioraNpgsqlMigrationsSqlGenerator.IdempotentDdlAnnotation, true);
            foreach (var table in ReferencedTables)
                migrationBuilder.Sql($"""
                    CREATE TRIGGER "TR_BusinessReferenceImmutable"
                    BEFORE UPDATE OF "ReferenceNumber" ON public."{table}"
                    FOR EACH ROW EXECUTE FUNCTION public.reqviora_preserve_business_reference()
                    """).Annotation(ReqvioraNpgsqlMigrationsSqlGenerator.IdempotentDdlAnnotation, true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in ReferencedTables)
                migrationBuilder.Sql($"DROP TRIGGER \"TR_BusinessReferenceImmutable\" ON public.\"{table}\"")
                    .Annotation(ReqvioraNpgsqlMigrationsSqlGenerator.IdempotentDdlAnnotation, true);
            migrationBuilder.Sql("DROP FUNCTION public.reqviora_preserve_business_reference()")
                .Annotation(ReqvioraNpgsqlMigrationsSqlGenerator.IdempotentDdlAnnotation, true);

            migrationBuilder.DropIndex(
                name: "IX_Workspaces_ReferenceId",
                table: "Workspaces");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Workspace_ReferenceNumber",
                table: "Workspaces");

            migrationBuilder.DropIndex(
                name: "IX_VoiceTranscripts_ReferenceId",
                table: "VoiceTranscripts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_VoiceTranscript_ReferenceNumber",
                table: "VoiceTranscripts");

            migrationBuilder.DropIndex(
                name: "IX_ValidationRuns_ReferenceId",
                table: "ValidationRuns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ValidationRun_ReferenceNumber",
                table: "ValidationRuns");

            migrationBuilder.DropIndex(
                name: "IX_Users_ReferenceId",
                table: "Users");

            migrationBuilder.DropCheckConstraint(
                name: "CK_User_ReferenceNumber",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Screens_ReferenceId",
                table: "Screens");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Screen_ReferenceNumber",
                table: "Screens");

            migrationBuilder.DropIndex(
                name: "IX_Requirements_ReferenceId",
                table: "Requirements");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Requirement_ReferenceNumber",
                table: "Requirements");

            migrationBuilder.DropIndex(
                name: "IX_Projects_ReferenceId",
                table: "Projects");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Project_ReferenceNumber",
                table: "Projects");

            migrationBuilder.DropIndex(
                name: "IX_ProjectPaymentOrders_ReferenceId",
                table: "ProjectPaymentOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProjectPaymentOrder_ReferenceNumber",
                table: "ProjectPaymentOrders");

            migrationBuilder.DropIndex(
                name: "IX_ProjectInvitations_ReferenceId",
                table: "ProjectInvitations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProjectInvitation_ReferenceNumber",
                table: "ProjectInvitations");

            migrationBuilder.DropIndex(
                name: "IX_ProjectDocuments_ReferenceId",
                table: "ProjectDocuments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ProjectDocument_ReferenceNumber",
                table: "ProjectDocuments");

            migrationBuilder.DropIndex(
                name: "IX_PaymentTransactions_ReferenceId",
                table: "PaymentTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentTransaction_ReferenceNumber",
                table: "PaymentTransactions");

            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_ReferenceId",
                table: "PaymentRefunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentRefund_ReferenceNumber",
                table: "PaymentRefunds");

            migrationBuilder.DropIndex(
                name: "IX_PaymentOrders_ReferenceId",
                table: "PaymentOrders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentOrder_ReferenceNumber",
                table: "PaymentOrders");

            migrationBuilder.DropIndex(
                name: "IX_PaymentAuditRecords_ReferenceId",
                table: "PaymentAuditRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentAuditRecord_ReferenceNumber",
                table: "PaymentAuditRecords");

            migrationBuilder.DropIndex(
                name: "IX_Features_ReferenceId",
                table: "Features");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Feature_ReferenceNumber",
                table: "Features");

            migrationBuilder.DropIndex(
                name: "IX_ExportRecords_ReferenceId",
                table: "ExportRecords");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExportRecord_ReferenceNumber",
                table: "ExportRecords");

            migrationBuilder.DropIndex(
                name: "IX_ExportJobDiagnostics_ReferenceId",
                table: "ExportJobDiagnostics");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExportJobDiagnostic_ReferenceNumber",
                table: "ExportJobDiagnostics");

            migrationBuilder.DropIndex(
                name: "IX_DesignDraftVersions_ReferenceId",
                table: "DesignDraftVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DesignDraftVersion_ReferenceNumber",
                table: "DesignDraftVersions");

            migrationBuilder.DropIndex(
                name: "IX_Blueprints_ReferenceId",
                table: "Blueprints");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Blueprint_ReferenceNumber",
                table: "Blueprints");

            migrationBuilder.DropIndex(
                name: "IX_AuditEvents_ReferenceId",
                table: "AuditEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AuditEvent_ReferenceNumber",
                table: "AuditEvents");

            migrationBuilder.DropIndex(
                name: "IX_ApprovedRevisions_ReferenceId",
                table: "ApprovedRevisions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ApprovedRevision_ReferenceNumber",
                table: "ApprovedRevisions");

            migrationBuilder.DropIndex(
                name: "IX_Approvals_ReferenceId",
                table: "Approvals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Approval_ReferenceNumber",
                table: "Approvals");

            migrationBuilder.DropIndex(
                name: "IX_AiJobs_ReferenceId",
                table: "AiJobs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AiJob_ReferenceNumber",
                table: "AiJobs");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "VoiceTranscripts");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ValidationRuns");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Screens");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Requirements");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ProjectPaymentOrders");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ProjectInvitations");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ProjectDocuments");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "PaymentRefunds");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "PaymentOrders");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "PaymentAuditRecords");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Features");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ExportRecords");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ExportJobDiagnostics");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "DesignDraftVersions");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Blueprints");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "ApprovedRevisions");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "Approvals");

            migrationBuilder.DropColumn(
                name: "ReferenceId",
                table: "AiJobs");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "VoiceTranscripts");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ValidationRuns");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Screens");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Requirements");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ProjectPaymentOrders");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ProjectInvitations");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ProjectDocuments");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "PaymentTransactions");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "PaymentRefunds");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "PaymentOrders");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "PaymentAuditRecords");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Features");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ExportRecords");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ExportJobDiagnostics");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "DesignDraftVersions");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Blueprints");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "AuditEvents");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "ApprovedRevisions");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "Approvals");

            migrationBuilder.DropColumn(
                name: "ReferenceNumber",
                table: "AiJobs");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceAIJ");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceAPR");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceAUD");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceBLP");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceDOC");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceEXJ");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceEXP");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceFTR");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceINV");

            migrationBuilder.DropSequence(
                name: "BusinessReferencePAY");

            migrationBuilder.DropSequence(
                name: "BusinessReferencePRJ");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceREQ");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceRFD");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceSCR");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceTXN");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceUSR");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceVAL");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceVER");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceVTR");

            migrationBuilder.DropSequence(
                name: "BusinessReferenceWSP");
        }
    }
}
