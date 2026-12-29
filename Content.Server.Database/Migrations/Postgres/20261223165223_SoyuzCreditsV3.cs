using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Content.Server.Database.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class SoyuzCreditsV3 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "auto_renew",
                table: "soyuz_credit_owned",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "payload",
                table: "soyuz_credit_owned",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "soyuz_credit_achievement",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    achievement_id = table.Column<string>(type: "text", nullable: false),
                    unlocked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_achievement", x => new { x.server_id, x.user_id, x.achievement_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_chronicle",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    server_id = table.Column<string>(type: "text", nullable: false),
                    at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    title = table.Column<string>(type: "text", nullable: false),
                    text = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_chronicle", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_feedback",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    comment = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_feedback", x => new { x.server_id, x.round_id, x.user_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_online",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    bucket = table.Column<long>(type: "bigint", nullable: false),
                    players = table.Column<int>(type: "integer", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_online", x => new { x.server_id, x.bucket });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_participant",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    character = table.Column<string>(type: "text", nullable: false),
                    job = table.Column<string>(type: "text", nullable: true),
                    survived = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_participant", x => new { x.server_id, x.round_id, x.user_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_record",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    key = table.Column<string>(type: "text", nullable: false),
                    value = table.Column<long>(type: "bigint", nullable: false),
                    holder_id = table.Column<Guid>(type: "uuid", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    set_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_record", x => new { x.server_id, x.key });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_referral_milestone",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    invitee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    milestone = table.Column<int>(type: "integer", nullable: false),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_referral_milestone", x => new { x.server_id, x.invitee_id, x.milestone });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_round",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    round_id = table.Column<int>(type: "integer", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ended_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    duration_seconds = table.Column<int>(type: "integer", nullable: false),
                    preset = table.Column<string>(type: "text", nullable: true),
                    players = table.Column<int>(type: "integer", nullable: false),
                    peak_online = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_round", x => new { x.server_id, x.round_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_streak",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    today_day = table.Column<int>(type: "integer", nullable: false),
                    today_seconds = table.Column<int>(type: "integer", nullable: false),
                    last_day = table.Column<int>(type: "integer", nullable: false),
                    current = table.Column<int>(type: "integer", nullable: false),
                    best = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_streak", x => new { x.server_id, x.user_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_weekly_playtime",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    week = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seconds = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_weekly_playtime", x => new { x.server_id, x.week, x.user_id });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_weekly_prize",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    week = table.Column<int>(type: "integer", nullable: false),
                    place = table.Column<int>(type: "integer", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seconds = table.Column<long>(type: "bigint", nullable: false),
                    amount = table.Column<long>(type: "bigint", nullable: false),
                    paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_weekly_prize", x => new { x.server_id, x.week, x.place });
                });

            migrationBuilder.CreateTable(
                name: "soyuz_credit_wish",
                columns: table => new
                {
                    server_id = table.Column<string>(type: "text", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<string>(type: "text", nullable: false),
                    added_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_price = table.Column<int>(type: "integer", nullable: false),
                    available = table.Column<bool>(type: "boolean", nullable: false),
                    affordable = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_soyuz_credit_wish", x => new { x.server_id, x.user_id, x.product_id });
                });

            migrationBuilder.CreateIndex(
                name: "IX_soyuz_credit_chronicle_server_id_at",
                table: "soyuz_credit_chronicle",
                columns: new[] { "server_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_soyuz_credit_participant_server_id_user_id",
                table: "soyuz_credit_participant",
                columns: new[] { "server_id", "user_id" });

            migrationBuilder.CreateIndex(
                name: "IX_soyuz_credit_streak_server_id_best",
                table: "soyuz_credit_streak",
                columns: new[] { "server_id", "best" });

            migrationBuilder.CreateIndex(
                name: "IX_soyuz_credit_weekly_playtime_server_id_week_seconds",
                table: "soyuz_credit_weekly_playtime",
                columns: new[] { "server_id", "week", "seconds" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "soyuz_credit_achievement");

            migrationBuilder.DropTable(
                name: "soyuz_credit_chronicle");

            migrationBuilder.DropTable(
                name: "soyuz_credit_feedback");

            migrationBuilder.DropTable(
                name: "soyuz_credit_online");

            migrationBuilder.DropTable(
                name: "soyuz_credit_participant");

            migrationBuilder.DropTable(
                name: "soyuz_credit_record");

            migrationBuilder.DropTable(
                name: "soyuz_credit_referral_milestone");

            migrationBuilder.DropTable(
                name: "soyuz_credit_round");

            migrationBuilder.DropTable(
                name: "soyuz_credit_streak");

            migrationBuilder.DropTable(
                name: "soyuz_credit_weekly_playtime");

            migrationBuilder.DropTable(
                name: "soyuz_credit_weekly_prize");

            migrationBuilder.DropTable(
                name: "soyuz_credit_wish");

            migrationBuilder.DropColumn(
                name: "auto_renew",
                table: "soyuz_credit_owned");

            migrationBuilder.DropColumn(
                name: "payload",
                table: "soyuz_credit_owned");
        }
    }
}
