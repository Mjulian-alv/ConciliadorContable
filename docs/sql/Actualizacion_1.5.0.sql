-- Fecha: 17/12/2026 - TAREA: 00301 - Linea: 1 - Actualización a la versión 1.5.0 de Conciliador Contable.
-- La 1.5.0 NO cambia el esquema de SQL Server: es la lectura del formato nuevo de BANCOS en Asientos para el estudio. Este script sólo deja registrada la versión.
-- Idempotente: se puede correr más de una vez. Hace falta únicamente si el usuario SQL con el que corre la aplicación no puede escribir en dbo
-- (la aplicación registra la versión sola al arrancar; si no puede, avisa en el ingreso y en api/version con el nombre de este script).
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
IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor > 1 OR (Mayor = 1 AND Menor >= 5))
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.5.0', 1, 5, 0, N'Actualizacion_1.5.0.sql');
GO
SELECT TOP 5 Version, FechaHora, Aplicacion FROM dbo.VersionSistema ORDER BY Id DESC;
GO
