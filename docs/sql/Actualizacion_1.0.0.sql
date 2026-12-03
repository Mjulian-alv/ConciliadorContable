-- Fecha: 03/12/2026 - TAREA: 00252 - Linea: 1 - Actualización a la versión 1.0.0 de Conciliador Contable (primera versión numerada).
-- Idempotente: se puede correr más de una vez. Crea dbo.VersionSistema y registra 1.0.0.
-- El resto del esquema (schemas bancos, arca y asientos) lo crea y actualiza la propia aplicación al arrancar, así que sólo hace falta correr este script
-- si el usuario SQL con el que corre la aplicación no puede crear tablas en dbo (la aplicación avisa en el ingreso y en api/version).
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

-- Registra la versión que esta actualización deja en la base (no pisa una más nueva ni repite la misma).
IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor >= 1) -- ya hay una 1.0.0 o una posterior
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.0.0', 1, 0, 0, N'Actualizacion_1.0.0.sql');
GO
