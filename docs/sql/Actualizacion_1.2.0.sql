-- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1, 3 - Actualización a la versión 1.2.0 de Conciliador Contable.
-- La 1.2.0 cambia el esquema de SQL Server:
--   * bancos.ConceptosEstandar.RequiereValidacion: marca de los conceptos cuya homologación no completa la CuentaFinal (Línea 1).
--   * bancos.ConceptosEstandarHistorial y su trigger: rastro de los cambios de marca y de cuenta de un concepto (Línea 1).
--   * TR_MovimientosArchivo_Historial pasa a auditar también CuentaFinal (Línea 3).
-- Idempotente: se puede correr más de una vez. La aplicación hace lo mismo sola al abrir el módulo si su usuario SQL puede alterar el
-- esquema; este script hace falta cuando no puede (y la aplicación avisa en el ingreso y en api/version con el nombre de este script).
-- No lleva «:ON ERROR EXIT» a propósito, para que se pueda correr también desde SSMS.
-- Base: alvesu.

-- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Columna de la marca «requiere validación»
IF COL_LENGTH(N'bancos.ConceptosEstandar', N'RequiereValidacion') IS NULL
    ALTER TABLE bancos.ConceptosEstandar ADD RequiereValidacion BIT NOT NULL
        CONSTRAINT DF_ConceptosEstandar_RequiereValidacion DEFAULT 0;
GO

IF OBJECT_ID(N'bancos.ConceptosEstandarHistorial', N'U') IS NULL
CREATE TABLE bancos.ConceptosEstandarHistorial (
    Id            BIGINT IDENTITY(1,1) CONSTRAINT PK_ConceptosEstandarHistorial PRIMARY KEY,
    IdConcepto    INT NOT NULL,
    Campo         NVARCHAR(30) NOT NULL,
    ValorAnterior NVARCHAR(400) NULL,
    ValorNuevo    NVARCHAR(400) NULL,
    Origen        NVARCHAR(40) NOT NULL,
    Usuario       NVARCHAR(100) NOT NULL,
    Fecha         DATETIME2(0) NOT NULL
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConceptosEstandarHistorial_Concepto')
    CREATE INDEX IX_ConceptosEstandarHistorial_Concepto ON bancos.ConceptosEstandarHistorial(IdConcepto, Fecha);
GO

-- Trigger del historial de conceptos: una fila por campo auditado que cambió. La cuenta se guarda como código.
CREATE OR ALTER TRIGGER bancos.TR_ConceptosEstandar_Historial ON bancos.ConceptosEstandar AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(RequiereValidacion) OR UPDATE(IdCuentaContable)) RETURN;
    DECLARE @Origen  NVARCHAR(40)  = ISNULL(CONVERT(NVARCHAR(40),  SESSION_CONTEXT(N'origen')),  N'Desconocido');
    DECLARE @Usuario NVARCHAR(100) = ISNULL(CONVERT(NVARCHAR(100), SESSION_CONTEXT(N'usuario')), SUSER_SNAME());
    DECLARE @Ahora   DATETIME2(0)  = SYSDATETIME();
    INSERT INTO bancos.ConceptosEstandarHistorial (IdConcepto, Campo, ValorAnterior, ValorNuevo, Origen, Usuario, Fecha)
    SELECT i.Id, c.Campo, c.Anterior, c.Nuevo, @Origen, @Usuario, @Ahora
    FROM inserted i
    JOIN deleted d ON d.Id = i.Id
    CROSS APPLY (VALUES
        (N'RequiereValidacion', CONVERT(NVARCHAR(400), d.RequiereValidacion), CONVERT(NVARCHAR(400), i.RequiereValidacion)),
        (N'CuentaContable',     (SELECT CONVERT(NVARCHAR(400), x.Cuenta) FROM bancos.CuentasContables x WHERE x.Id = d.IdCuentaContable),
                                (SELECT CONVERT(NVARCHAR(400), x.Cuenta) FROM bancos.CuentasContables x WHERE x.Id = i.IdCuentaContable))
    ) c (Campo, Anterior, Nuevo)
    WHERE EXISTS (SELECT c.Anterior EXCEPT SELECT c.Nuevo);
END
GO

-- Trigger del historial de movimientos: igual al anterior más CuentaFinal.
CREATE OR ALTER TRIGGER bancos.TR_MovimientosArchivo_Historial ON bancos.MovimientosArchivo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(ConceptoEstandar) OR UPDATE(ConceptoFinal) OR UPDATE(CuentaFinal) OR UPDATE(Conciliado) OR UPDATE(ConciliadoFecha)) RETURN;
    DECLARE @Origen  NVARCHAR(40)  = ISNULL(CONVERT(NVARCHAR(40),  SESSION_CONTEXT(N'origen')),  N'Desconocido');
    DECLARE @Usuario NVARCHAR(100) = ISNULL(CONVERT(NVARCHAR(100), SESSION_CONTEXT(N'usuario')), SUSER_SNAME());
    DECLARE @Ahora   DATETIME2(0)  = SYSDATETIME();
    INSERT INTO bancos.MovimientosArchivoHistorial (IdMovimiento, IdArchivo, Campo, ValorAnterior, ValorNuevo, Origen, Usuario, Fecha)
    SELECT i.Id, i.IdArchivo, c.Campo, c.Anterior, c.Nuevo, @Origen, @Usuario, @Ahora
    FROM inserted i
    JOIN deleted d ON d.Id = i.Id
    CROSS APPLY (VALUES
        (N'ConceptoEstandar', CONVERT(NVARCHAR(400), d.ConceptoEstandar), CONVERT(NVARCHAR(400), i.ConceptoEstandar)),
        (N'ConceptoFinal',    CONVERT(NVARCHAR(400), d.ConceptoFinal),    CONVERT(NVARCHAR(400), i.ConceptoFinal)),
        (N'CuentaFinal',      CONVERT(NVARCHAR(400), d.CuentaFinal),      CONVERT(NVARCHAR(400), i.CuentaFinal)),
        (N'Conciliado',       CONVERT(NVARCHAR(400), d.Conciliado),       CONVERT(NVARCHAR(400), i.Conciliado)),
        (N'ConciliadoFecha',  CONVERT(NVARCHAR(400), d.ConciliadoFecha, 23), CONVERT(NVARCHAR(400), i.ConciliadoFecha, 23))
    ) c (Campo, Anterior, Nuevo)
    WHERE EXISTS (SELECT c.Anterior EXCEPT SELECT c.Nuevo);
END
GO

-- Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - Usuario que trae el archivo externo (ERP), opcional. Las sesiones ya creadas quedan con Usuario NULL.
IF COL_LENGTH(N'bancos.ConciliacionItemsExternos', N'Usuario') IS NULL
    ALTER TABLE bancos.ConciliacionItemsExternos ADD Usuario NVARCHAR(100) NULL;
GO

-- Registra la 1.2.0 salvo que la base ya esté en esa versión o en una posterior (se compara por número, no por texto).
-- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - Revisión 1 (hallazgo 4): sólo registra la versión si la migración quedó completa; si un lote falló (p. ej. sin ALTER sobre la tabla) avisa y no registra.
IF COL_LENGTH(N'bancos.ConceptosEstandar', N'RequiereValidacion') IS NULL
   OR OBJECT_ID(N'bancos.ConceptosEstandarHistorial', N'U') IS NULL
   OR NOT EXISTS (SELECT 1 FROM sys.triggers WHERE name = N'TR_MovimientosArchivo_Historial' AND OBJECT_DEFINITION(object_id) LIKE N'%CuentaFinal%')
   OR NOT EXISTS (SELECT 1 FROM sys.triggers WHERE name = N'TR_ConceptosEstandar_Historial')
    RAISERROR(N'La migración 1.2.0 quedó incompleta: revisá los errores de arriba y volvé a ejecutar el script. La versión NO se registró.', 16, 1);
ELSE IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor > 1 OR (Mayor = 1 AND Menor >= 2))
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.2.0', 1, 2, 0, N'Actualizacion_1.2.0.sql');
GO
