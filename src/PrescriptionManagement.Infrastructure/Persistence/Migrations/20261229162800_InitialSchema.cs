using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrescriptionManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "customers",
                columns: table => new
                {
                    customer_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    full_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    address = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false),
                    birth_date = table.Column<DateOnly>(type: "date", nullable: false),
                    registration = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    identity_version = table.Column<long>(type: "bigint", nullable: false, defaultValue: 1L),
                    allergy_reviewed_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    condition_reviewed_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    history_reviewed_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customers", x => x.customer_id);
                    table.CheckConstraint("ck_customers_identity_version", "identity_version >= 1");
                    table.CheckConstraint("ck_customers_registration", "registration IN ('active','inactive')");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "medicines",
                columns: table => new
                {
                    medicine_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    display_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    dob_check = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_medicines", x => x.medicine_id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "staff",
                columns: table => new
                {
                    staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    identity_ref = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, collation: "utf8mb4_0900_bin"),
                    display_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff", x => x.staff_id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "staff_accounts",
                columns: table => new
                {
                    identity_ref = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false, collation: "utf8mb4_0900_bin"),
                    normalized_user_name = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    password_hash = table.Column<string>(type: "varchar(512)", maxLength: 512, nullable: false),
                    is_active = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_accounts", x => x.identity_ref);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stores",
                columns: table => new
                {
                    store_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    store_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    time_zone = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stores", x => x.store_id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "allergies",
                columns: table => new
                {
                    allergy_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    customer_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    substance = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_allergies", x => x.allergy_id);
                    table.ForeignKey(
                        name: "fk_allergies_customers",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "customer_conditions",
                columns: table => new
                {
                    condition_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    customer_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    description = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_customer_conditions", x => x.condition_id);
                    table.ForeignKey(
                        name: "fk_customer_conditions_customers",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "prior_medications",
                columns: table => new
                {
                    prior_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    customer_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    medicine_name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    source_ref = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false, collation: "utf8mb4_0900_bin"),
                    taken_on = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prior_medications", x => x.prior_id);
                    table.ForeignKey(
                        name: "fk_prior_medications_customers",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "audit_events",
                columns: table => new
                {
                    event_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    at_utc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    actor_staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    role = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    scope_snapshot = table.Column<string>(type: "json", nullable: false),
                    action = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    outcome = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    reason = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    target_ref = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    correlation_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_audit_events", x => x.event_id);
                    table.CheckConstraint("ck_audit_events_outcome", "outcome IN ('allowed','denied','failed')");
                    table.ForeignKey(
                        name: "fk_audit_events_staff",
                        column: x => x.actor_staff_id,
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "organisation_grants",
                columns: table => new
                {
                    grant_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    active_from = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    active_until = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_organisation_grants", x => x.grant_id);
                    table.UniqueConstraint("uq_organisation_grants_grant_id_staff_id", x => new { x.grant_id, x.staff_id });
                    table.CheckConstraint("ck_organisation_grants_dates", "active_until IS NULL OR active_until > active_from");
                    table.ForeignKey(
                        name: "fk_organisation_grants_staff",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "staff_assignments",
                columns: table => new
                {
                    assignment_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    store_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    role = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    active_from = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    active_until = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_assignments", x => x.assignment_id);
                    table.UniqueConstraint("uq_staff_assignments_assignment_id_staff_id_role", x => new { x.assignment_id, x.staff_id, x.role });
                    table.CheckConstraint("ck_staff_assignments_dates", "active_until IS NULL OR active_until > active_from");
                    table.CheckConstraint("ck_staff_assignments_role", "role IN ('counter','inventory','manager')");
                    table.ForeignKey(
                        name: "fk_staff_assignments_staff",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_assignments_stores",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "store_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stock_batches",
                columns: table => new
                {
                    batch_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    store_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    medicine_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    lot_code = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: false),
                    on_hand = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_batches", x => x.batch_id);
                    table.CheckConstraint("ck_stock_batches_on_hand", "on_hand >= 0");
                    table.ForeignKey(
                        name: "fk_stock_batches_medicines",
                        column: x => x.medicine_id,
                        principalTable: "medicines",
                        principalColumn: "medicine_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_batches_stores",
                        column: x => x.store_id,
                        principalTable: "stores",
                        principalColumn: "store_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "staff_sessions",
                columns: table => new
                {
                    session_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    ticket_digest = table.Column<byte[]>(type: "varbinary(32)", nullable: false),
                    selected_role = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    grant_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    context_version = table.Column<int>(type: "int", nullable: false),
                    issued_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    last_seen = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    expires_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    revoked_at = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_staff_sessions", x => x.session_id);
                    table.UniqueConstraint("uq_staff_sessions_session_id_staff_id", x => new { x.session_id, x.staff_id });
                    table.CheckConstraint("ck_staff_sessions_scope", "(grant_id IS NULL AND selected_role IN ('none','counter','inventory','manager')) OR (grant_id IS NOT NULL AND selected_role = 'administrator')");
                    table.CheckConstraint("ck_staff_sessions_ticket_len", "OCTET_LENGTH(ticket_digest) = 32");
                    table.CheckConstraint("ck_staff_sessions_time", "last_seen < expires_at");
                    table.CheckConstraint("ck_staff_sessions_version", "context_version >= 1");
                    table.ForeignKey(
                        name: "fk_staff_sessions_organisation_grants",
                        columns: x => new { x.grant_id, x.staff_id },
                        principalTable: "organisation_grants",
                        principalColumns: new[] { "grant_id", "staff_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_staff_sessions_staff",
                        column: x => x.staff_id,
                        principalTable: "staff",
                        principalColumn: "staff_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "prescription_requests",
                columns: table => new
                {
                    request_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    customer_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    opened_by = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    state = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                    revision = table.Column<int>(type: "int", nullable: false),
                    opened_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prescription_requests", x => x.request_id);
                    table.CheckConstraint("ck_prescription_requests_dates", "updated_at >= opened_at");
                    table.CheckConstraint("ck_prescription_requests_revision", "revision >= 1");
                    table.CheckConstraint("ck_prescription_requests_state", "state IN ('draft','pendingId','ready','refused','cancelled','completed')");
                    table.ForeignKey(
                        name: "fk_prescription_requests_customers",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "customer_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_prescription_requests_staff_assignments",
                        column: x => x.opened_by,
                        principalTable: "staff_assignments",
                        principalColumn: "assignment_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "session_assignments",
                columns: table => new
                {
                    session_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    assignment_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    staff_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    role = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_assignments", x => new { x.session_id, x.assignment_id });
                    table.ForeignKey(
                        name: "fk_session_assignments_staff_assignments",
                        columns: x => new { x.assignment_id, x.staff_id, x.role },
                        principalTable: "staff_assignments",
                        principalColumns: new[] { "assignment_id", "staff_id", "role" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_session_assignments_staff_sessions",
                        columns: x => new { x.session_id, x.staff_id },
                        principalTable: "staff_sessions",
                        principalColumns: new[] { "session_id", "staff_id" },
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "completions",
                columns: table => new
                {
                    request_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    receipt_ref = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    confirmed_by = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    completed_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_completions", x => x.request_id);
                    table.ForeignKey(
                        name: "fk_completions_prescription_requests",
                        column: x => x.request_id,
                        principalTable: "prescription_requests",
                        principalColumn: "request_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_completions_staff_assignments",
                        column: x => x.confirmed_by,
                        principalTable: "staff_assignments",
                        principalColumn: "assignment_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "request_items",
                columns: table => new
                {
                    item_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    request_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    medicine_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    units = table.Column<int>(type: "int", nullable: false),
                    medicine_name_snapshot = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: true),
                    usable_after = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_request_items", x => x.item_id);
                    table.CheckConstraint("ck_request_items_units", "units >= 1");
                    table.CheckConstraint("ck_request_items_usable_after", "usable_after IS NULL OR usable_after >= 0");
                    table.ForeignKey(
                        name: "fk_request_items_medicines",
                        column: x => x.medicine_id,
                        principalTable: "medicines",
                        principalColumn: "medicine_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_request_items_prescription_requests",
                        column: x => x.request_id,
                        principalTable: "prescription_requests",
                        principalColumn: "request_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "verifications",
                columns: table => new
                {
                    event_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    request_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    checked_by = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    revision = table.Column<int>(type: "int", nullable: false),
                    check_type = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    outcome = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    checked_at = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_verifications", x => x.event_id);
                    table.CheckConstraint("ck_verifications_outcome", "outcome IN ('pass','fail','unavailable')");
                    table.CheckConstraint("ck_verifications_revision", "revision >= 1");
                    table.CheckConstraint("ck_verifications_type", "check_type IN ('customerMatch','productDob')");
                    table.ForeignKey(
                        name: "fk_verifications_prescription_requests",
                        column: x => x.request_id,
                        principalTable: "prescription_requests",
                        principalColumn: "request_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_verifications_staff_assignments",
                        column: x => x.checked_by,
                        principalTable: "staff_assignments",
                        principalColumn: "assignment_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "stock_movements",
                columns: table => new
                {
                    item_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    batch_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    units = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_stock_movements", x => new { x.item_id, x.batch_id });
                    table.CheckConstraint("ck_stock_movements_units", "units >= 1");
                    table.ForeignKey(
                        name: "fk_stock_movements_request_items",
                        column: x => x.item_id,
                        principalTable: "request_items",
                        principalColumn: "item_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_stock_movements_stock_batches",
                        column: x => x.batch_id,
                        principalTable: "stock_batches",
                        principalColumn: "batch_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "session_encounters",
                columns: table => new
                {
                    session_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false, collation: "utf8mb4_0900_bin"),
                    lookup_generation = table.Column<long>(type: "bigint", nullable: false),
                    context_version = table.Column<int>(type: "int", nullable: false),
                    request_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    verification_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    assignment_id = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true, collation: "utf8mb4_0900_bin"),
                    request_revision = table.Column<int>(type: "int", nullable: true),
                    identity_version = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_session_encounters", x => x.session_id);
                    table.CheckConstraint("ck_session_encounters_binding", "(request_id IS NULL AND verification_id IS NULL AND assignment_id IS NULL AND request_revision IS NULL AND identity_version IS NULL) OR (request_id IS NOT NULL AND verification_id IS NOT NULL AND assignment_id IS NOT NULL AND request_revision >= 1 AND identity_version >= 1)");
                    table.CheckConstraint("ck_session_encounters_ctx", "context_version >= 1");
                    table.CheckConstraint("ck_session_encounters_gen", "lookup_generation >= 1");
                    table.ForeignKey(
                        name: "fk_session_encounters_prescription_requests",
                        column: x => x.request_id,
                        principalTable: "prescription_requests",
                        principalColumn: "request_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_session_encounters_staff_assignments",
                        column: x => x.assignment_id,
                        principalTable: "staff_assignments",
                        principalColumn: "assignment_id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_session_encounters_staff_sessions",
                        column: x => x.session_id,
                        principalTable: "staff_sessions",
                        principalColumn: "session_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_session_encounters_verifications",
                        column: x => x.verification_id,
                        principalTable: "verifications",
                        principalColumn: "event_id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "ix_allergies_customer_id",
                table: "allergies",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_action_at_utc_event_id",
                table: "audit_events",
                columns: new[] { "action", "at_utc", "event_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_actor_staff_id",
                table: "audit_events",
                column: "actor_staff_id");

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_at_utc_event_id",
                table: "audit_events",
                columns: new[] { "at_utc", "event_id" });

            migrationBuilder.CreateIndex(
                name: "ix_audit_events_correlation_id",
                table: "audit_events",
                column: "correlation_id");

            migrationBuilder.CreateIndex(
                name: "ix_completions_completed_at_request_id",
                table: "completions",
                columns: new[] { "completed_at", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_completions_confirmed_by",
                table: "completions",
                column: "confirmed_by");

            migrationBuilder.CreateIndex(
                name: "uq_completions_receipt_ref",
                table: "completions",
                column: "receipt_ref",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_conditions_customer_id",
                table: "customer_conditions",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "uq_organisation_grants_staff_id_active_from",
                table: "organisation_grants",
                columns: new[] { "staff_id", "active_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_prescription_requests_customer_id_state_request_id",
                table: "prescription_requests",
                columns: new[] { "customer_id", "state", "request_id" });

            migrationBuilder.CreateIndex(
                name: "ix_prescription_requests_opened_by_state",
                table: "prescription_requests",
                columns: new[] { "opened_by", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_prior_medications_customer_id_taken_on_prior_id",
                table: "prior_medications",
                columns: new[] { "customer_id", "taken_on", "prior_id" });

            migrationBuilder.CreateIndex(
                name: "uq_prior_medications_source_ref",
                table: "prior_medications",
                column: "source_ref",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_request_items_medicine_id_request_id",
                table: "request_items",
                columns: new[] { "medicine_id", "request_id" });

            migrationBuilder.CreateIndex(
                name: "uq_request_items_request_id_medicine_id",
                table: "request_items",
                columns: new[] { "request_id", "medicine_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_session_assignments_assignment_id_staff_id_role",
                table: "session_assignments",
                columns: new[] { "assignment_id", "staff_id", "role" });

            migrationBuilder.CreateIndex(
                name: "ix_session_assignments_session_id_staff_id",
                table: "session_assignments",
                columns: new[] { "session_id", "staff_id" });

            migrationBuilder.CreateIndex(
                name: "ix_session_encounters_assignment_id",
                table: "session_encounters",
                column: "assignment_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_encounters_request_id",
                table: "session_encounters",
                column: "request_id");

            migrationBuilder.CreateIndex(
                name: "ix_session_encounters_verification_id",
                table: "session_encounters",
                column: "verification_id");

            migrationBuilder.CreateIndex(
                name: "uq_staff_identity_ref",
                table: "staff",
                column: "identity_ref",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_staff_accounts_normalized_user_name",
                table: "staff_accounts",
                column: "normalized_user_name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_staff_assignments_store_id",
                table: "staff_assignments",
                column: "store_id");

            migrationBuilder.CreateIndex(
                name: "uq_staff_assignments_staff_id_role_store_id_active_from",
                table: "staff_assignments",
                columns: new[] { "staff_id", "role", "store_id", "active_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_staff_sessions_expires_at",
                table: "staff_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_staff_sessions_grant_id_staff_id",
                table: "staff_sessions",
                columns: new[] { "grant_id", "staff_id" });

            migrationBuilder.CreateIndex(
                name: "ix_staff_sessions_staff_id_revoked_at",
                table: "staff_sessions",
                columns: new[] { "staff_id", "revoked_at" });

            migrationBuilder.CreateIndex(
                name: "uq_staff_sessions_session_id_staff_id_selected_role",
                table: "staff_sessions",
                columns: new[] { "session_id", "staff_id", "selected_role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_staff_sessions_ticket_digest",
                table: "staff_sessions",
                column: "ticket_digest",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_batches_medicine_id",
                table: "stock_batches",
                column: "medicine_id");

            migrationBuilder.CreateIndex(
                name: "ix_stock_batches_store_id_medicine_id_expires_on_batch_id",
                table: "stock_batches",
                columns: new[] { "store_id", "medicine_id", "expires_on", "batch_id" });

            migrationBuilder.CreateIndex(
                name: "uq_stock_batches_store_id_medicine_id_lot_code",
                table: "stock_batches",
                columns: new[] { "store_id", "medicine_id", "lot_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_stock_movements_batch_id_item_id",
                table: "stock_movements",
                columns: new[] { "batch_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "ix_verifications_checked_by",
                table: "verifications",
                column: "checked_by");

            migrationBuilder.CreateIndex(
                name: "ix_verifications_request_id_revision_check_type_checked_at_event",
                table: "verifications",
                columns: new[] { "request_id", "revision", "check_type", "checked_at", "event_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "allergies");

            migrationBuilder.DropTable(
                name: "audit_events");

            migrationBuilder.DropTable(
                name: "completions");

            migrationBuilder.DropTable(
                name: "customer_conditions");

            migrationBuilder.DropTable(
                name: "prior_medications");

            migrationBuilder.DropTable(
                name: "session_assignments");

            migrationBuilder.DropTable(
                name: "session_encounters");

            migrationBuilder.DropTable(
                name: "staff_accounts");

            migrationBuilder.DropTable(
                name: "stock_movements");

            migrationBuilder.DropTable(
                name: "staff_sessions");

            migrationBuilder.DropTable(
                name: "verifications");

            migrationBuilder.DropTable(
                name: "request_items");

            migrationBuilder.DropTable(
                name: "stock_batches");

            migrationBuilder.DropTable(
                name: "organisation_grants");

            migrationBuilder.DropTable(
                name: "prescription_requests");

            migrationBuilder.DropTable(
                name: "medicines");

            migrationBuilder.DropTable(
                name: "customers");

            migrationBuilder.DropTable(
                name: "staff_assignments");

            migrationBuilder.DropTable(
                name: "staff");

            migrationBuilder.DropTable(
                name: "stores");
        }
    }
}
