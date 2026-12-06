using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Atilen.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Highlights : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HighlightClips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VideoId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SquadId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TeamId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartSeconds = table.Column<decimal>(type: "decimal(7,1)", precision: 7, scale: 1, nullable: false),
                    EndSeconds = table.Column<decimal>(type: "decimal(7,1)", precision: 7, scale: 1, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    Error = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    Height = table.Column<int>(type: "int", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RenderingStartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RenderedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HighlightClips", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HighlightPosters",
                columns: table => new
                {
                    ClipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HighlightPosters", x => x.ClipId);
                    table.ForeignKey(
                        name: "FK_HighlightPosters_HighlightClips_ClipId",
                        column: x => x.ClipId,
                        principalTable: "HighlightClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Highlights",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerCoachId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OwnerPlayerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Origin = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SentByName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Highlights", x => x.Id);
                    table.CheckConstraint("CK_Highlights_Owner", "([OwnerCoachId] IS NOT NULL AND [OwnerPlayerId] IS NULL) OR ([OwnerCoachId] IS NULL AND [OwnerPlayerId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Highlights_Coaches_OwnerCoachId",
                        column: x => x.OwnerCoachId,
                        principalTable: "Coaches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Highlights_HighlightClips_ClipId",
                        column: x => x.ClipId,
                        principalTable: "HighlightClips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Highlights_Players_OwnerPlayerId",
                        column: x => x.OwnerPlayerId,
                        principalTable: "Players",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HighlightPlayers",
                columns: table => new
                {
                    SquadPlayerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HighlightId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HighlightPlayers", x => new { x.HighlightId, x.SquadPlayerId });
                    table.ForeignKey(
                        name: "FK_HighlightPlayers_Highlights_HighlightId",
                        column: x => x.HighlightId,
                        principalTable: "Highlights",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                table: "ErrorMessages",
                columns: new[] { "Code", "Language", "Message" },
                values: new object[,]
                {
                    { "highlight.already_saved", "es", "Ya tienes guardado ese mismo tramo del vídeo." },
                    { "highlight.clip_not_pending", "es", "La jugada no está en cola para prepararse." },
                    { "highlight.clip_not_rendering", "es", "La jugada no se está preparando." },
                    { "highlight.kind_invalid", "es", "Ese tipo de jugada no existe." },
                    { "highlight.length", "es", "Una jugada dura entre {0} y {1} segundos." },
                    { "highlight.limit_reached", "es", "Ya tienes {0} jugadas guardadas, el máximo: borra alguna para guardar más." },
                    { "highlight.no_recipients", "es", "Ninguno de esos jugadores tiene cuenta en la app o ya tiene esta jugada." },
                    { "highlight.not_allowed", "es", "Solo el cuerpo técnico y los jugadores de la plantilla pueden guardar jugadas de este vídeo." },
                    { "highlight.not_found", "es", "Esa jugada no existe o no es tuya." },
                    { "highlight.not_ready", "es", "La jugada todavía se está preparando: en unos segundos se podrá ver." },
                    { "highlight.owner_invalid", "es", "Las jugadas se guardan en la biblioteca de un técnico o de un jugador." },
                    { "highlight.player_not_in_squad", "es", "Los protagonistas tienen que ser jugadores en activo de la plantilla del vídeo." },
                    { "highlight.poster_invalid", "es", "La portada de la jugada no es válida." },
                    { "highlight.range_invalid", "es", "El tramo de la jugada no es válido: el final tiene que ir después del inicio y dentro del vídeo." },
                    { "highlight.send_not_allowed", "es", "Solo el cuerpo técnico vigente de la plantilla puede mandar sus jugadas a los jugadores." },
                    { "highlight.too_many_players", "es", "Una jugada puede tener como mucho {0} protagonistas." }
                });

            migrationBuilder.CreateIndex(
                name: "IX_HighlightClips_Status",
                table: "HighlightClips",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_HighlightClips_TeamId",
                table: "HighlightClips",
                column: "TeamId");

            migrationBuilder.CreateIndex(
                name: "IX_HighlightClips_VideoId_StartSeconds_EndSeconds",
                table: "HighlightClips",
                columns: new[] { "VideoId", "StartSeconds", "EndSeconds" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_ClipId_OwnerUserId",
                table: "Highlights",
                columns: new[] { "ClipId", "OwnerUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_OwnerCoachId",
                table: "Highlights",
                column: "OwnerCoachId");

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_OwnerPlayerId",
                table: "Highlights",
                column: "OwnerPlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_Highlights_OwnerUserId",
                table: "Highlights",
                column: "OwnerUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HighlightPlayers");

            migrationBuilder.DropTable(
                name: "HighlightPosters");

            migrationBuilder.DropTable(
                name: "Highlights");

            migrationBuilder.DropTable(
                name: "HighlightClips");

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.already_saved", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.clip_not_pending", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.clip_not_rendering", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.kind_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.length", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.limit_reached", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.no_recipients", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.not_allowed", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.not_found", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.not_ready", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.owner_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.player_not_in_squad", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.poster_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.range_invalid", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.send_not_allowed", "es" });

            migrationBuilder.DeleteData(
                table: "ErrorMessages",
                keyColumns: new[] { "Code", "Language" },
                keyValues: new object[] { "highlight.too_many_players", "es" });
        }
    }
}
