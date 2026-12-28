using ExpenseTracker.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace ExpenseTracker.Tests;

/// <summary>Runs when the suite uses the production roles (docker/postgres/roles.sql), as CI does.</summary>
public sealed class RuntimeRoleFact : FactAttribute
{
    public RuntimeRoleFact()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES_OWNER")))
            Skip = "Requires the separate runtime and owner roles.";
    }
}

[Collection("Api")]
public class DatabaseRoleTests(TestApiFactory factory)
{
    [RuntimeRoleFact]
    public async Task Runtime_role_has_no_administrative_attributes_and_owns_nothing()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var attributes = await db.Database.SqlQueryRaw<bool>("""
            SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls AS "Value"
            FROM pg_roles WHERE rolname = current_user
            """).SingleAsync();
        Assert.False(attributes);
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*)::int AS "Value" FROM pg_class WHERE relowner = current_user::regrole
            """).SingleAsync());
        Assert.Equal(0, await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*)::int AS "Value" FROM pg_auth_members WHERE member = current_user::regrole
            """).SingleAsync());
    }

    [RuntimeRoleFact]
    public async Task Every_application_table_is_usable_by_the_runtime_role()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var missing = await db.Database.SqlQueryRaw<string>("""
            SELECT relname::text AS "Value" FROM pg_class
            WHERE relnamespace = 'public'::regnamespace AND relkind = 'r'
              AND relname NOT IN ('__EFMigrationsHistory', 'AccountDeletionRecords')
              AND NOT (has_table_privilege(oid, 'SELECT') AND has_table_privilege(oid, 'INSERT')
                       AND has_table_privilege(oid, 'UPDATE') AND has_table_privilege(oid, 'DELETE'))
            """).ToListAsync();
        Assert.Empty(missing);
    }

    [RuntimeRoleTheory]
    [InlineData("CREATE TABLE runtime_probe (id int)")]
    [InlineData("ALTER TABLE \"Users\" ADD COLUMN runtime_probe int")]
    [InlineData("DROP TABLE \"Budgets\"")]
    [InlineData("TRUNCATE \"Users\" CASCADE")]
    [InlineData("CREATE ROLE runtime_probe")]
    [InlineData("CREATE DATABASE runtime_probe")]
    [InlineData("SET ROLE expense_owner")]
    [InlineData("CREATE TEMP TABLE runtime_probe (id int)")]
    [InlineData("COPY (SELECT 1) TO PROGRAM 'true'")]
    [InlineData("SELECT pg_read_file('PG_VERSION')")]
    [InlineData("SELECT * FROM pg_authid")]
    [InlineData("SELECT * FROM \"__EFMigrationsHistory\"")]
    [InlineData("UPDATE \"AccountDeletionRecords\" SET \"DeletedAt\" = now()")]
    [InlineData("DELETE FROM \"AccountDeletionRecords\"")]
    public async Task Runtime_role_is_refused(string sql)
    {
        await using var connection = new NpgsqlConnection(Environment.GetEnvironmentVariable("EXPENSE_TEST_POSTGRES"));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }
}

public sealed class RuntimeRoleTheory : TheoryAttribute
{
    public RuntimeRoleTheory() => Skip = new RuntimeRoleFact().Skip;
}
