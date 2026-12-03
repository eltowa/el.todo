using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Api.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202023657_BackfillDisplayNames : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // §13.2.1: backfill display_name from the email local-part. Batched and
        // idempotent; safe to rerun if a batch is interrupted.
        migrationBuilder.Sql(
            """
            DO $$
            DECLARE
                affected integer;
            BEGIN
                LOOP
                    WITH batch AS (
                        SELECT id
                        FROM app.asp_net_users
                        WHERE display_name = ''
                        ORDER BY id
                        LIMIT 10000
                        FOR UPDATE SKIP LOCKED)
                    UPDATE app.asp_net_users u
                    SET display_name = coalesce(
                            nullif(btrim(left(split_part(
                                coalesce(nullif(u.email, ''), nullif(u.user_name, ''), 'User'),
                                '@', 1), 100)), ''),
                            'User'),
                        updated_at = now()
                    FROM batch
                    WHERE u.id = batch.id;

                    GET DIAGNOSTICS affected = ROW_COUNT;
                    EXIT WHEN affected = 0;
                END LOOP;
            END $$;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Forward-only data backfill; there is no safe inverse.
    }
}
