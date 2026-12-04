#!/usr/bin/env bash
set -euo pipefail

[[ "${GITHUB_ACTIONS:-}" == true && "${1:-}" =~ ^[a-f0-9]{64}$ ]]
container="$1"
suffix="$(openssl rand -hex 12)"
source_db="reqviora_backup_$suffix"
restored_db="reqviora_restore_$suffix"

# The Actions service container is disposable and the generated databases are unique.
docker exec -i "$container" bash -c \
    'export SQLCMDPASSWORD="$MSSQL_SA_PASSWORD"; exec /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -b' <<SQL
CREATE DATABASE [$source_db]
ON PRIMARY (NAME = N'${source_db}_data', FILENAME = N'/var/opt/mssql/data/${source_db}.mdf')
LOG ON (NAME = N'${source_db}_log', FILENAME = N'/var/opt/mssql/data/${source_db}.ldf');
GO
USE [$source_db];
CREATE TABLE dbo.Users (Id uniqueidentifier PRIMARY KEY);
CREATE TABLE dbo.Projects (Id uniqueidentifier PRIMARY KEY, OwnerId uniqueidentifier NOT NULL REFERENCES dbo.Users(Id));
CREATE TABLE dbo.PaymentOrders (
    Id uniqueidentifier PRIMARY KEY,
    ProjectId uniqueidentifier NOT NULL REFERENCES dbo.Projects(Id),
    AmountMinor bigint NOT NULL
);
INSERT dbo.Users VALUES ('75921762-c77e-426f-a5e4-ce38c017391f');
INSERT dbo.Projects VALUES ('910f0d5a-fb39-4dc4-ba26-ada5e72188b8','75921762-c77e-426f-a5e4-ce38c017391f');
INSERT dbo.PaymentOrders VALUES ('ffc4fbee-91fa-4dce-a3f0-47ac0382880b','910f0d5a-fb39-4dc4-ba26-ada5e72188b8',1234);
GO
USE [master];
BACKUP DATABASE [$source_db] TO DISK = N'/var/opt/mssql/data/${source_db}.bak' WITH COPY_ONLY, CHECKSUM;
RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/data/${source_db}.bak' WITH CHECKSUM;
RESTORE DATABASE [$restored_db] FROM DISK = N'/var/opt/mssql/data/${source_db}.bak'
    WITH CHECKSUM,
    MOVE N'${source_db}_data' TO N'/var/opt/mssql/data/${restored_db}.mdf',
    MOVE N'${source_db}_log' TO N'/var/opt/mssql/data/${restored_db}.ldf';
GO
USE [$restored_db];
IF NOT EXISTS (
    SELECT 1 FROM dbo.PaymentOrders payment
    JOIN dbo.Projects project ON project.Id = payment.ProjectId
    JOIN dbo.Users owner ON owner.Id = project.OwnerId
    WHERE payment.Id = 'ffc4fbee-91fa-4dce-a3f0-47ac0382880b'
      AND project.Id = '910f0d5a-fb39-4dc4-ba26-ada5e72188b8'
      AND owner.Id = '75921762-c77e-426f-a5e4-ce38c017391f'
      AND payment.AmountMinor = 1234
)
    THROW 51000, 'Restored SQL Server fixture is incomplete.', 1;
PRINT 'SQL Server backup and isolated restore verified.';
GO
SQL
