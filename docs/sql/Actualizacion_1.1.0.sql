-- Fecha: 07/12/2026 - TAREA: 00264 - Linea: 1 - Actualización a la versión 1.1.0 de Conciliador Contable.
-- La 1.1.0 NO cambia el esquema de SQL Server: lo que agrega (administración de usuarios y permisos en la web, TAREA 00263) vive en el SQLite
-- de usuarios, y su tabla UsuariosAuditoria la crea la propia web la primera vez que escribe. Este script sólo deja registrada la versión.
-- Idempotente: se puede correr más de una vez. Hace falta únicamente si el usuario SQL con el que corre la aplicación no puede escribir en dbo
-- (la aplicación registra la versión sola al arrancar; si no puede, avisa en el ingreso y en api/version con el nombre de este script).
-- No lleva «:ON ERROR EXIT» a propósito, para que se pueda correr también desde SSMS: si el CREATE TABLE fallara, el INSERT falla igual porque
-- la tabla no existiría, así que no puede quedar una versión registrada sin la tabla.
-- Base: alvesu.
IF OBJECT_ID(N'dbo.VersionSistema', N'U') IS NULL
CREATE TABLE dbo.VersionSistema (
    Id         INT IDENTITY(1,1) CONSTRAINT PK_VersionSistema PRIMARY KEY,
    Version    VARCHAR(20)   NOT NULL,
    Mayor      INT           NOT NULL,
    Menor      INT           NOT NULL,
    Parche     INT           NOT NULL,
    FechaHora  DATETIME2(0)  NOT NULL CONSTRAINT DF_VersionSistema_Fecha DEFAULT SYSDATETIME(),
    Aplicacion NVARCHAR(60)  NOT NULL
);
GO

-- Registra la 1.1.0 salvo que la base ya esté en esa versión o en una posterior (se compara por número, no por texto).
IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor > 1 OR (Mayor = 1 AND Menor >= 1))
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.1.0', 1, 1, 0, N'Actualizacion_1.1.0.sql');
GO
