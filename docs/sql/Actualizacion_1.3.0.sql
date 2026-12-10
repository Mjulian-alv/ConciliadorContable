-- Fecha: 10/12/2026 - TAREA: 00270 - Linea: 1 - Actualización a la versión 1.3.0 de Conciliador Contable.
-- La 1.3.0 agrega al esquema de SQL Server la columna bancos.ConciliacionItemsExternos.Usuario (TAREA 00268, línea 9): el usuario que trae el
-- archivo externo (ERP), que se muestra y se exporta con el resultado. Las sesiones ya creadas quedan con Usuario NULL.
-- Si la base viene de la 1.1.1 o anterior, correr ANTES Actualizacion_1.2.0.sql (este script avisa y no registra la versión si falta).
-- Idempotente. La aplicación hace lo mismo sola al abrir el módulo si su usuario SQL puede alterar el esquema; este script hace falta cuando no puede.
-- No lleva «:ON ERROR EXIT» a propósito, para que se pueda correr también desde SSMS.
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

IF COL_LENGTH(N'bancos.ConciliacionItemsExternos', N'Usuario') IS NULL
    ALTER TABLE bancos.ConciliacionItemsExternos ADD Usuario NVARCHAR(100) NULL;
GO

-- Sólo registra la versión si la migración quedó completa (esta columna y lo de la 1.2.0); si no, avisa.
IF COL_LENGTH(N'bancos.ConciliacionItemsExternos', N'Usuario') IS NULL
   OR COL_LENGTH(N'bancos.ConceptosEstandar', N'RequiereValidacion') IS NULL
    RAISERROR(N'La migración 1.3.0 quedó incompleta (¿falta correr Actualizacion_1.2.0.sql?). La versión NO se registró.', 16, 1);
ELSE IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor > 1 OR (Mayor = 1 AND Menor >= 3))
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.3.0', 1, 3, 0, N'Actualizacion_1.3.0.sql');
GO

SELECT TOP 5 Version, FechaHora, Aplicacion FROM dbo.VersionSistema ORDER BY Id DESC;
