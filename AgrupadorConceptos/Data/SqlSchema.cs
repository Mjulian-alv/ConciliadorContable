namespace AgrupadorConceptos.Data
{
    /// <summary>
    /// DDL idempotente del schema bancos. Se ejecuta en cada arranque
    /// (mismo criterio que el viejo CREATE TABLE IF NOT EXISTS de SQLite).
    /// </summary>
    internal static class SqlSchema
    {
        public const string Ddl = @"
IF SCHEMA_ID(N'bancos') IS NULL EXEC(N'CREATE SCHEMA bancos');

IF OBJECT_ID(N'bancos.PerfilesBanco', N'U') IS NULL
CREATE TABLE bancos.PerfilesBanco (
    Id                  INT IDENTITY(1,1) CONSTRAINT PK_PerfilesBanco PRIMARY KEY,
    NombreBanco         NVARCHAR(200) NOT NULL,
    ColumnaConcepto     NVARCHAR(100) NOT NULL,
    ColumnaDescripcion  NVARCHAR(100) NULL,
    EsCodigo            BIT NOT NULL,
    FilaEncabezado      INT NOT NULL CONSTRAINT DF_PerfilesBanco_Fila DEFAULT 1,
    TipoImporte         INT NOT NULL,
    ColumnaImporteUnico NVARCHAR(100) NULL,
    ColumnaDebe         NVARCHAR(100) NULL,
    ColumnaHaber        NVARCHAR(100) NULL,
    ColumnaFecha        NVARCHAR(100) NULL
);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 1 - Catalogo de cuentas contables del legacy
IF OBJECT_ID(N'bancos.CuentasContables', N'U') IS NULL
CREATE TABLE bancos.CuentasContables (
    Id          INT IDENTITY(1,1) CONSTRAINT PK_CuentasContables PRIMARY KEY,
    Cuenta      NVARCHAR(50) NOT NULL,
    Descripcion NVARCHAR(300) NOT NULL,
    CentroCosto NVARCHAR(50) NULL
);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 1 - Indice compuesto simple, sin expresion en la clave
-- SQL Server no acepta CREATE INDEX sobre una expresion (ISNULL(...)) en la lista de columnas;
-- alcanza con indexar las columnas tal cual, porque SQL Server ya trata dos NULL de CentroCosto
-- como iguales a los fines de la unicidad (a diferencia del estandar ANSI), asi que el efecto
-- practico -no duplicar (Cuenta, CentroCosto), incluido CentroCosto NULL- es el mismo.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_CuentasContables_CuentaCentro')
    CREATE UNIQUE INDEX UX_CuentasContables_CuentaCentro
        ON bancos.CuentasContables(Cuenta, CentroCosto);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 2 - Cuenta contable de referencia del perfil
IF COL_LENGTH(N'bancos.PerfilesBanco', N'IdCuentaContable') IS NULL
    ALTER TABLE bancos.PerfilesBanco ADD IdCuentaContable INT NULL
        CONSTRAINT FK_Perfil_CuentaContable REFERENCES bancos.CuentasContables(Id);

IF OBJECT_ID(N'bancos.ConceptosEstandar', N'U') IS NULL
CREATE TABLE bancos.ConceptosEstandar (
    Id     INT IDENTITY(1,1) CONSTRAINT PK_ConceptosEstandar PRIMARY KEY,
    Nombre NVARCHAR(200) NOT NULL CONSTRAINT UQ_ConceptosEstandar_Nombre UNIQUE
);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 3 - Cuenta contable del concepto estandar
IF COL_LENGTH(N'bancos.ConceptosEstandar', N'IdCuentaContable') IS NULL
    ALTER TABLE bancos.ConceptosEstandar ADD IdCuentaContable INT NULL
        CONSTRAINT FK_Concepto_CuentaContable REFERENCES bancos.CuentasContables(Id);

-- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Marca «requiere validación» del concepto estándar
-- Un concepto marcado se homologa como siempre pero no completa la CuentaFinal del movimiento: es de revisión posterior.
-- Marcar o desmarcar no toca los movimientos ya importados.
IF COL_LENGTH(N'bancos.ConceptosEstandar', N'RequiereValidacion') IS NULL
    ALTER TABLE bancos.ConceptosEstandar ADD RequiereValidacion BIT NOT NULL
        CONSTRAINT DF_ConceptosEstandar_RequiereValidacion DEFAULT 0;

-- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Historial de cambios de ConceptosEstandar (marca y cuenta)
-- Sin FK a propósito, igual que MovimientosArchivoHistorial: el rastro sobrevive a la baja del concepto.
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
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConceptosEstandarHistorial_Concepto')
    CREATE INDEX IX_ConceptosEstandarHistorial_Concepto ON bancos.ConceptosEstandarHistorial(IdConcepto, Fecha);

IF OBJECT_ID(N'bancos.HomologacionConceptos', N'U') IS NULL
CREATE TABLE bancos.HomologacionConceptos (
    Id                 INT IDENTITY(1,1) CONSTRAINT PK_HomologacionConceptos PRIMARY KEY,
    IdPerfilBanco      INT NOT NULL CONSTRAINT FK_Homologacion_Perfil
                           REFERENCES bancos.PerfilesBanco(Id),
    ValorOriginal      NVARCHAR(400) NOT NULL,
    IdConceptoEstandar INT NOT NULL CONSTRAINT FK_Homologacion_Concepto
                           REFERENCES bancos.ConceptosEstandar(Id)
);

IF OBJECT_ID(N'bancos.ArchivosImportados', N'U') IS NULL
CREATE TABLE bancos.ArchivosImportados (
    Id            INT IDENTITY(1,1) CONSTRAINT PK_ArchivosImportados PRIMARY KEY,
    IdPerfilBanco INT NOT NULL CONSTRAINT FK_Archivos_Perfil
                      REFERENCES bancos.PerfilesBanco(Id),
    NombreArchivo NVARCHAR(500) NOT NULL,
    Fecha         DATETIME2(0) NOT NULL
);

IF OBJECT_ID(N'bancos.MovimientosArchivo', N'U') IS NULL
CREATE TABLE bancos.MovimientosArchivo (
    Id                  INT IDENTITY(1,1) CONSTRAINT PK_MovimientosArchivo PRIMARY KEY,
    IdArchivo           INT NOT NULL CONSTRAINT FK_Movimientos_Archivo
                            REFERENCES bancos.ArchivosImportados(Id) ON DELETE CASCADE,
    -- Fecha: 13/10/2026 - TAREA: 00083 - Linea: 1 - Las fechas se validan al ingresar.
    Fecha               DATE NOT NULL,
    ConceptoOriginal    NVARCHAR(400) NULL,
    DescripcionOriginal NVARCHAR(1000) NULL,
    Debitos             DECIMAL(18,2) NULL,
    Creditos            DECIMAL(18,2) NULL,
    ConceptoEstandar    NVARCHAR(200) NULL,
    ConceptoFinal       NVARCHAR(400) NULL
);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 4 - Cuenta final del movimiento
IF COL_LENGTH(N'bancos.MovimientosArchivo', N'CuentaFinal') IS NULL
    ALTER TABLE bancos.MovimientosArchivo ADD CuentaFinal NVARCHAR(50) NULL;

-- Fecha: 23/10/2026 - TAREA: 00125 - Linea: 1 - Marca de movimiento conciliado y su fecha
-- Las escribe el cierre de la conciliación interna y externa, y el marcado manual del procesador.
-- Antes existían sólo en las bases tocadas a mano: una base creada desde este esquema fallaba al finalizar.
IF COL_LENGTH(N'bancos.MovimientosArchivo', N'Conciliado') IS NULL
    ALTER TABLE bancos.MovimientosArchivo ADD Conciliado BIT NOT NULL CONSTRAINT DF_MovimientosArchivo_Conciliado DEFAULT 0;
IF COL_LENGTH(N'bancos.MovimientosArchivo', N'ConciliadoFecha') IS NULL
    ALTER TABLE bancos.MovimientosArchivo ADD ConciliadoFecha DATE NULL;

IF OBJECT_ID(N'bancos.ConciliacionSesiones', N'U') IS NULL
CREATE TABLE bancos.ConciliacionSesiones (
    Id                 INT IDENTITY(1,1) CONSTRAINT PK_ConciliacionSesiones PRIMARY KEY,
    Nombre             NVARCHAR(200) NOT NULL,
    FechaCreacion      DATETIME2(0) NOT NULL,
    IdArchivoImportado INT NOT NULL CONSTRAINT FK_Sesiones_Archivo
                           REFERENCES bancos.ArchivosImportados(Id),
    ConceptosJson      NVARCHAR(MAX) NOT NULL CONSTRAINT DF_Sesiones_Conceptos DEFAULT N'[]',
    Estado             NVARCHAR(50) NOT NULL CONSTRAINT DF_Sesiones_Estado DEFAULT N'EnProceso',
    ArchivosJson       NVARCHAR(MAX) NULL
);

-- Fecha: 23/10/2026 - TAREA: 00125 - Linea: 2 - Fecha en que se finalizó la sesión externa
IF COL_LENGTH(N'bancos.ConciliacionSesiones', N'FinalizacionFecha') IS NULL
    ALTER TABLE bancos.ConciliacionSesiones ADD FinalizacionFecha DATE NULL;

IF OBJECT_ID(N'bancos.ConciliacionItemsExternos', N'U') IS NULL
CREATE TABLE bancos.ConciliacionItemsExternos (
    Id         INT IDENTITY(1,1) CONSTRAINT PK_ConciliacionItemsExternos PRIMARY KEY,
    IdSesion   INT NOT NULL CONSTRAINT FK_ItemsExt_Sesion
                   REFERENCES bancos.ConciliacionSesiones(Id),
    -- Fecha: 13/10/2026 - TAREA: 00083 - Linea: 1 - Igual contrato para los archivos externos.
    Fecha      DATE NOT NULL,
    Importe    DECIMAL(18,2) NOT NULL,
    Detalle    NVARCHAR(1000) NULL,
    Conciliado BIT NOT NULL CONSTRAINT DF_ItemsExt_Conciliado DEFAULT 0
);

-- Fecha: 10/12/2026 - TAREA: 00268 - Linea: 9 - Usuario que trae el archivo externo (ERP), opcional
IF COL_LENGTH(N'bancos.ConciliacionItemsExternos', N'Usuario') IS NULL
    ALTER TABLE bancos.ConciliacionItemsExternos ADD Usuario NVARCHAR(100) NULL;

IF OBJECT_ID(N'bancos.ConciliacionPares', N'U') IS NULL
CREATE TABLE bancos.ConciliacionPares (
    Id                    INT IDENTITY(1,1) CONSTRAINT PK_ConciliacionPares PRIMARY KEY,
    IdSesion              INT NOT NULL CONSTRAINT FK_Pares_Sesion
                              REFERENCES bancos.ConciliacionSesiones(Id),
    IdItemExterno         INT NOT NULL CONSTRAINT FK_Pares_Item
                              REFERENCES bancos.ConciliacionItemsExternos(Id),
    IdMovimientoProcesado INT NOT NULL,
    TipoMatch             NVARCHAR(50) NOT NULL,
    FechaConciliacion     DATETIME2(0) NOT NULL
);

-- Fecha: 05/09/2026 - TAREA: 00021 - Linea: 5 - Rediseno: sin elegir perfil, un solo rango de fechas
-- No se elige perfil al armar la sesion: se concilian debitos contra creditos de TODOS los
-- extractos dentro de un rango de fechas unico (la exclusion de pares del mismo archivo importado
-- vive en el matching, no en el alta). La tabla es nueva y sin datos reales todavia, asi que se
-- recrea en vez de migrar columna por columna; ConciliacionInternaPares depende de ella (FK), se
-- borra primero.
IF COL_LENGTH(N'bancos.ConciliacionInternaSesiones', N'IdPerfilA') IS NOT NULL
BEGIN
    IF OBJECT_ID(N'bancos.ConciliacionInternaPares', N'U') IS NOT NULL
        DROP TABLE bancos.ConciliacionInternaPares;
    DROP TABLE bancos.ConciliacionInternaSesiones;
END

IF OBJECT_ID(N'bancos.ConciliacionInternaSesiones', N'U') IS NULL
CREATE TABLE bancos.ConciliacionInternaSesiones (
    Id            INT IDENTITY(1,1) CONSTRAINT PK_ConciliacionInternaSesiones PRIMARY KEY,
    Nombre        NVARCHAR(200) NOT NULL,
    FechaCreacion DATETIME2(0) NOT NULL,
    FechaDesde    DATE NOT NULL,
    FechaHasta    DATE NOT NULL,
    ConceptosJson NVARCHAR(MAX) NOT NULL CONSTRAINT DF_SesionesInternas_Conceptos DEFAULT N'[]',
    Estado        NVARCHAR(50) NOT NULL CONSTRAINT DF_SesionesInternas_Estado DEFAULT N'EnProceso'
);

-- Fecha: 23/10/2026 - TAREA: 00125 - Linea: 1 - Fecha en que se finalizó la sesión interna
IF COL_LENGTH(N'bancos.ConciliacionInternaSesiones', N'FinalizacionFecha') IS NULL
    ALTER TABLE bancos.ConciliacionInternaSesiones ADD FinalizacionFecha DATE NULL;

IF OBJECT_ID(N'bancos.ConciliacionInternaPares', N'U') IS NULL
CREATE TABLE bancos.ConciliacionInternaPares (
    Id                INT IDENTITY(1,1) CONSTRAINT PK_ConciliacionInternaPares PRIMARY KEY,
    IdSesion          INT NOT NULL CONSTRAINT FK_ParesInternos_Sesion
                          REFERENCES bancos.ConciliacionInternaSesiones(Id),
    IdMovimientoA     INT NOT NULL,
    IdMovimientoB     INT NOT NULL,
    TipoMatch         NVARCHAR(50) NOT NULL,
    FechaConciliacion DATETIME2(0) NOT NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosArchivo_IdArchivo')
    CREATE INDEX IX_MovimientosArchivo_IdArchivo   ON bancos.MovimientosArchivo(IdArchivo);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_HomologacionConceptos_IdPerfil')
    CREATE INDEX IX_HomologacionConceptos_IdPerfil ON bancos.HomologacionConceptos(IdPerfilBanco);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ArchivosImportados_IdPerfil')
    CREATE INDEX IX_ArchivosImportados_IdPerfil    ON bancos.ArchivosImportados(IdPerfilBanco);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionItemsExt_IdSesion')
    CREATE INDEX IX_ConciliacionItemsExt_IdSesion  ON bancos.ConciliacionItemsExternos(IdSesion);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionPares_IdSesion')
    CREATE INDEX IX_ConciliacionPares_IdSesion     ON bancos.ConciliacionPares(IdSesion);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionInternaPares_IdSesion')
    CREATE INDEX IX_ConciliacionInternaPares_IdSesion ON bancos.ConciliacionInternaPares(IdSesion);
-- Fecha: 11/09/2026 - TAREA: 00021 - Linea: 5 - Un movimiento no puede quedar conciliado dos veces en la misma sesion
-- Sin esto, dos desempates manuales de un mismo Auto-conciliar (con listas de candidatos que se
-- superponen) podian terminar asignando el mismo credito a dos debitos distintos: nada en la base
-- lo impedia, ConciliarPar solo chequeaba conflictos contra OTRAS sesiones EnProceso.
-- Dedupe primero: bases que ya vinieron probando esta pantalla antes del fix pueden tener el
-- duplicado que lo motivo. Sin este paso, el CREATE UNIQUE INDEX de abajo falla sobre esos datos
-- y rompe TODA la inicializacion del schema (no solo esta tabla), no solo la tabla nueva. Se
-- conserva el par mas viejo (Id mas bajo) de cada duplicado y se borra el resto; es idempotente,
-- en una base sin duplicados no borra nada.
IF OBJECT_ID(N'bancos.ConciliacionInternaPares', N'U') IS NOT NULL
BEGIN
    DELETE p1 FROM bancos.ConciliacionInternaPares p1
    WHERE EXISTS (SELECT 1 FROM bancos.ConciliacionInternaPares p2
                  WHERE p2.IdSesion = p1.IdSesion AND p2.IdMovimientoA = p1.IdMovimientoA AND p2.Id < p1.Id);
    DELETE p1 FROM bancos.ConciliacionInternaPares p1
    WHERE EXISTS (SELECT 1 FROM bancos.ConciliacionInternaPares p2
                  WHERE p2.IdSesion = p1.IdSesion AND p2.IdMovimientoB = p1.IdMovimientoB AND p2.Id < p1.Id);
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ConciliacionInternaPares_MovimientoA')
    CREATE UNIQUE INDEX UX_ConciliacionInternaPares_MovimientoA ON bancos.ConciliacionInternaPares(IdSesion, IdMovimientoA);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_ConciliacionInternaPares_MovimientoB')
    CREATE UNIQUE INDEX UX_ConciliacionInternaPares_MovimientoB ON bancos.ConciliacionInternaPares(IdSesion, IdMovimientoB);

-- Fecha: 05/11/2026 - TAREA: 00162 - Linea: 2 - Índices por movimiento para saber si está apareado
-- Los índices que ya había en los pares son por sesión (IdSesion, IdMovimiento): sirven para buscar dentro de una sesión,
-- no para preguntar por un movimiento en todas. Sin estos, cada guardia de apareado recorre la tabla entera de pares.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionPares_IdMovimiento')
    CREATE INDEX IX_ConciliacionPares_IdMovimiento ON bancos.ConciliacionPares(IdMovimientoProcesado);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionInternaPares_MovA')
    CREATE INDEX IX_ConciliacionInternaPares_MovA ON bancos.ConciliacionInternaPares(IdMovimientoA);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ConciliacionInternaPares_MovB')
    CREATE INDEX IX_ConciliacionInternaPares_MovB ON bancos.ConciliacionInternaPares(IdMovimientoB);

-- Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - Blindaje del archivo (cierre de homologación) y baja como archivo inactivo
-- Blindado: con el archivo blindado sólo se puede conciliar; el resto exige desblindar con la clave maestra.
-- Activo = 0 es la baja: la fila del archivo queda y sus movimientos se archivan comprimidos en MovimientosJson.
IF COL_LENGTH(N'bancos.ArchivosImportados', N'Blindado') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD Blindado BIT NOT NULL CONSTRAINT DF_ArchivosImportados_Blindado DEFAULT 0;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'BlindadoFecha') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD BlindadoFecha DATETIME2(0) NULL;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'BlindadoPor') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD BlindadoPor NVARCHAR(100) NULL;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'Activo') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD Activo BIT NOT NULL CONSTRAINT DF_ArchivosImportados_Activo DEFAULT 1;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'InactivoFecha') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD InactivoFecha DATETIME2(0) NULL;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'InactivoPor') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD InactivoPor NVARCHAR(100) NULL;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'CantMovimientos') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD CantMovimientos INT NULL;
IF COL_LENGTH(N'bancos.ArchivosImportados', N'MovimientosJson') IS NULL
    ALTER TABLE bancos.ArchivosImportados ADD MovimientosJson VARBINARY(MAX) NULL;

-- Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2 - Historial de cambios de MovimientosArchivo
-- Sin FK a propósito: el historial sobrevive a la baja del movimiento y del archivo.
IF OBJECT_ID(N'bancos.MovimientosArchivoHistorial', N'U') IS NULL
CREATE TABLE bancos.MovimientosArchivoHistorial (
    Id            BIGINT IDENTITY(1,1) CONSTRAINT PK_MovimientosArchivoHistorial PRIMARY KEY,
    IdMovimiento  INT NOT NULL,
    IdArchivo     INT NOT NULL,
    Campo         NVARCHAR(30) NOT NULL,
    ValorAnterior NVARCHAR(400) NULL,
    ValorNuevo    NVARCHAR(400) NULL,
    Origen        NVARCHAR(40) NOT NULL,
    Usuario       NVARCHAR(100) NOT NULL,
    Fecha         DATETIME2(0) NOT NULL
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosArchivoHistorial_Movimiento')
    CREATE INDEX IX_MovimientosArchivoHistorial_Movimiento ON bancos.MovimientosArchivoHistorial(IdMovimiento, Fecha);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_MovimientosArchivoHistorial_Archivo')
    CREATE INDEX IX_MovimientosArchivoHistorial_Archivo ON bancos.MovimientosArchivoHistorial(IdArchivo, Origen);

-- Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - Registro de blindar / desblindar, incluidos los intentos fallidos
IF OBJECT_ID(N'bancos.BlindajeLog', N'U') IS NULL
CREATE TABLE bancos.BlindajeLog (
    Id        INT IDENTITY(1,1) CONSTRAINT PK_BlindajeLog PRIMARY KEY,
    IdArchivo INT NOT NULL,
    Accion    NVARCHAR(30) NOT NULL,
    Usuario   NVARCHAR(100) NOT NULL,
    Fecha     DATETIME2(0) NOT NULL,
    Motivo    NVARCHAR(500) NULL
);

-- Fecha: 26/10/2026 - TAREA: 00135 - Linea: 3 - Clave maestra única del sistema (hash PBKDF2, nunca la clave) y control de intentos
IF OBJECT_ID(N'bancos.ClaveMaestra', N'U') IS NULL
CREATE TABLE bancos.ClaveMaestra (
    Id               INT NOT NULL CONSTRAINT PK_ClaveMaestra PRIMARY KEY CONSTRAINT CK_ClaveMaestra_Unica CHECK (Id = 1),
    Hash             VARBINARY(64) NOT NULL,
    Sal              VARBINARY(32) NOT NULL,
    Iteraciones      INT NOT NULL,
    FechaCambio      DATETIME2(0) NOT NULL,
    CambiadoPor      NVARCHAR(100) NOT NULL,
    IntentosFallidos INT NOT NULL CONSTRAINT DF_ClaveMaestra_Intentos DEFAULT 0,
    BloqueadoHasta   DATETIME2(0) NULL
);
";

        // Fecha: 26/10/2026 - TAREA: 00135 - Linea: 2 - Trigger del historial: una fila por campo auditado que cambió
        // Vive en una constante aparte porque CREATE TRIGGER tiene que ser la primera sentencia de su lote. Cubre toda vía de
        // escritura, incluidas las que se agreguen después. Origen y usuario los informa DatabaseHelper.Open con SESSION_CONTEXT;
        // sin ellos queda 'Desconocido' y el login de SQL. EXCEPT compara con NULL como valor (NULL = NULL).
        public const string TriggerHistorial = @"
CREATE OR ALTER TRIGGER bancos.TR_MovimientosArchivo_Historial ON bancos.MovimientosArchivo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    -- Fecha: 09/12/2026 - TAREA: 00268 - Linea: 3 - CuentaFinal también se audita: antes un cambio de cuenta no dejaba rastro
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
END";

        // Fecha: 09/12/2026 - TAREA: 00268 - Linea: 1 - Trigger del historial de conceptos estándar: marca y cuenta
        // Misma mecánica que TriggerHistorial (origen y usuario por SESSION_CONTEXT, EXCEPT para comparar con NULL). La cuenta se
        // guarda como código, no como Id, para que el historial se lea sin cruzar con CuentasContables.
        public const string TriggerHistorialConceptos = @"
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
END";
    }
}
