using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IdempotencyKeys",
                columns: table => new
                {
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Operation = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ResponseJson = table.Column<string>(type: "text", nullable: false),
                    StatusCode = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdempotencyKeys", x => new { x.WorldId, x.Operation, x.Key });
                });

            migrationBuilder.CreateTable(
                name: "OutboxEvents",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    LastError = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxEvents", x => x.EventId);
                });

            migrationBuilder.CreateTable(
                name: "Purchases",
                columns: table => new
                {
                    PurchaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    UnitCost = table.Column<long>(type: "bigint", nullable: false),
                    TotalCost = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProposedBy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ConfirmedBy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Note = table.Column<string>(type: "character varying(280)", maxLength: 280, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConfirmedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Purchases", x => x.PurchaseId);
                });

            migrationBuilder.CreateTable(
                name: "SyntheticUsers",
                columns: table => new
                {
                    UserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DisplayNameRu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DisplayNameEn = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Roles = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SyntheticUsers", x => x.UserName);
                });

            migrationBuilder.CreateTable(
                name: "Worlds",
                columns: table => new
                {
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    Budget = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Worlds", x => x.WorldId);
                });

            migrationBuilder.CreateTable(
                name: "WorldInventory",
                columns: table => new
                {
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorldInventory", x => new { x.WorldId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_WorldInventory_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorldParticipants",
                columns: table => new
                {
                    WorldId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UserName = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    DisplayNameRu = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DisplayNameEn = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorldParticipants", x => new { x.WorldId, x.UserName });
                    table.ForeignKey(
                        name: "FK_WorldParticipants_Worlds_WorldId",
                        column: x => x.WorldId,
                        principalTable: "Worlds",
                        principalColumn: "WorldId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEvents_PublishedAtUtc",
                table: "OutboxEvents",
                column: "PublishedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEvents_PublishedAtUtc_OccurredAtUtc",
                table: "OutboxEvents",
                columns: new[] { "PublishedAtUtc", "OccurredAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Purchases_WorldId_CreatedAtUtc",
                table: "Purchases",
                columns: new[] { "WorldId", "CreatedAtUtc" });

            // Synthetic demo seed: no real identities, no passwords, no secrets.
            migrationBuilder.InsertData(
                table: "SyntheticUsers",
                columns: new[] { "UserName", "DisplayNameRu", "DisplayNameEn", "Roles", "WorldId" },
                values: new object[,]
                {
                    { "alice", "Алиса", "Alice", "participant", "demo-world-1" },
                    { "bob", "Боб", "Bob", "participant", "demo-world-1" },
                    { "mallory", "Мэллори", "Mallory", "participant", null },
                    { "admin", "Админ", "Admin", "admin", null },
                });

            migrationBuilder.InsertData(
                table: "Worlds",
                columns: new[] { "WorldId", "Version", "Budget", "Currency", "CreatedAtUtc" },
                values: new object[,]
                {
                    { "demo-world-1", 1L, 1000L, "DV", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) },
                });

            migrationBuilder.InsertData(
                table: "WorldParticipants",
                columns: new[] { "WorldId", "UserName", "Order", "DisplayNameRu", "DisplayNameEn" },
                values: new object[,]
                {
                    { "demo-world-1", "alice", 0, "Алиса", "Alice" },
                    { "demo-world-1", "bob", 1, "Боб", "Bob" },
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdempotencyKeys");

            migrationBuilder.DropTable(
                name: "OutboxEvents");

            migrationBuilder.DropTable(
                name: "Purchases");

            migrationBuilder.DropTable(
                name: "SyntheticUsers");

            migrationBuilder.DropTable(
                name: "WorldInventory");

            migrationBuilder.DropTable(
                name: "WorldParticipants");

            migrationBuilder.DropTable(
                name: "Worlds");
        }
    }
}
