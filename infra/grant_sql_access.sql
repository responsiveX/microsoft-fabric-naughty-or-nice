-- grant_sql_access.sql
--
-- Creates contained database users for the identities that read the Children's Registry:
--
--   - The shared app identity (the North Pole Hotline sender reads Child and Household to pick reporters).
--   - The Fabric workspace identity (the Copy job and Copy activity read every registry table).
--
-- Both get db_datareader only. Nothing outside the loader writes to the registry.
--
-- Run it against the database (not master) as the Entra admin of the server (entraAdminLogin), or as a
-- member of it when it is a group. The server uses Entra-only authentication, and only an Entra principal
-- can run CREATE USER ... FROM EXTERNAL PROVIDER.
-- The values come from the deployment outputs and the parameter file:
--
--   sqlcmd -S <sqlServerFqdn> -d <sqlDatabaseName> --authentication-method ActiveDirectoryDefault -i grant_sql_access.sql ^
--     -v AppIdentityName="<appIdentityName>" AppIdentityObjectId="<appIdentityPrincipalId>" ^
--        FabricWorkspaceName="<Fabric workspace name>" FabricWorkspaceObjectId="<fabricWorkspacePrincipalId>"
--
-- WITH OBJECT_ID binds each user to the service principal object ID, so the user name is only a label.

SET NOCOUNT ON;

DECLARE @Principals TABLE (UserName sysname NOT NULL, ObjectId nvarchar(36) NOT NULL);

INSERT INTO @Principals (UserName, ObjectId)
VALUES
    (N'$(AppIdentityName)', N'$(AppIdentityObjectId)'),
    (N'$(FabricWorkspaceName)', N'$(FabricWorkspaceObjectId)');

DECLARE @UserName sysname, @ObjectId nvarchar(36), @Sql nvarchar(max);

DECLARE principal_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT UserName, ObjectId FROM @Principals;

OPEN principal_cursor;
FETCH NEXT FROM principal_cursor INTO @UserName, @ObjectId;

WHILE @@FETCH_STATUS = 0
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = @UserName)
    BEGIN
        SET @Sql = N'CREATE USER ' + QUOTENAME(@UserName)
            + N' FROM EXTERNAL PROVIDER WITH OBJECT_ID = ''' + REPLACE(@ObjectId, N'''', N'''''') + N''';';
        EXEC (@Sql);
    END

    IF IS_ROLEMEMBER(N'db_datareader', @UserName) = 0
    BEGIN
        SET @Sql = N'ALTER ROLE db_datareader ADD MEMBER ' + QUOTENAME(@UserName) + N';';
        EXEC (@Sql);
    END

    PRINT N'Granted db_datareader to ' + @UserName + N'.';

    FETCH NEXT FROM principal_cursor INTO @UserName, @ObjectId;
END

CLOSE principal_cursor;
DEALLOCATE principal_cursor;
