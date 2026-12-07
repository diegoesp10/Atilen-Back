using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefereeRatingClips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RefereeRatingClips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Verdict = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Call = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Minute = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(280)", maxLength: 280, nullable: true),
                    HiddenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    HiddenByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RatingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefereeRatingClips", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RefereeRatingClips_HighlightClips_ClipId",
                        column: x => x.ClipId,
                        principalTable: "HighlightClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RefereeRatingClips_RefereeRatings_RatingId",
                        column: x => x.RatingId,
                        principalTable: "RefereeRatings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "referee.clip_call_invalid", "es", "Elige si la jugada es un acierto o un error y de qué decisión." },
                    { "referee.clip_minute_range", "es", "El minuto del partido va de 0 a {0}." },
                    { "referee.clip_not_found", "es", "La jugada '{0}' no existe." },
                    { "referee.clip_not_ready", "es", "La jugada aún se está preparando: vuelve a intentarlo en unos segundos." },
                    { "referee.clip_repeated", "es", "Has adjuntado dos veces la misma jugada." },
                    { "referee.clip_video_invalid", "es", "Las jugadas se recortan del vídeo de este partido que subió tu equipo." },
                    { "referee.no_vote_clips", "es", "«No votado» va sin jugadas: si quieres enseñar algo, pon una nota." },
                    { "referee.too_many_clips", "es", "Una nota lleva como mucho {0} jugadas." }
                });

            migrationBuilder.CreateIndex(
                name: "IX_RefereeRatingClips_ClipId",
                table: "RefereeRatingClips",
                column: "ClipId");

            migrationBuilder.CreateIndex(
                name: "IX_RefereeRatingClips_RatingId",
                table: "RefereeRatingClips",
                column: "RatingId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RefereeRatingClips");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_call_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_minute_range", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_not_found", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_not_ready", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_repeated", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.clip_video_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.no_vote_clips", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "referee.too_many_clips", "es" });
        }
    }
}
