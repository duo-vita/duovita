using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DuoVita.Migrations.Migrations
{
    /// <inheritdoc />
    public partial class IdempotencyScopingAndOutboxAttempts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastAttemptUtc",
                table: "OutboxEvents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Actor",
                table: "IdempotencyKeys",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "IdempotencyKeys",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastAttemptUtc",
                table: "OutboxEvents");

            migrationBuilder.DropColumn(
                name: "Actor",
                table: "IdempotencyKeys");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "IdempotencyKeys");
        }
    }
}
