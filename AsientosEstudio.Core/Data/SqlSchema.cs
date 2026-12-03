// Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7,8 - DDL idempotente del schema asientos (base común alvesu). Se ejecuta al abrir el módulo, igual que el del Agrupador.
// Sin tabla de mapeos de cuentas ni plan de cuentas: se decidió que esta herramienta no los usa (guía, «Cambios respecto del prompt»).
namespace AsientosEstudio.Core.Data;

internal static class SqlSchema
{
    public const string Ddl = @"
IF SCHEMA_ID(N'asientos') IS NULL EXEC(N'CREATE SCHEMA asientos');

-- Fecha: 03/12/2026 - TAREA: 00180 - Linea: 8 - Parámetros del TXT (carpeta, codificación, formato de fecha, numeración, fila de títulos, tamaño máximo): clave y valor.
IF OBJECT_ID(N'asientos.Configuracion', N'U') IS NULL
CREATE TABLE asientos.Configuracion (
    Clave NVARCHAR(60)  NOT NULL CONSTRAINT PK_AsientosConfiguracion PRIMARY KEY,
    Valor NVARCHAR(400) NOT NULL
);

-- Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Una fila por TXT generado: quién, cuándo, de qué Excel (hash), con qué parámetros y qué salió (totales y hash del TXT).
-- El TXT en sí no se guarda: es función del Excel y de los parámetros, y queda como archivo en la carpeta de destino.
IF OBJECT_ID(N'asientos.Generaciones', N'U') IS NULL
CREATE TABLE asientos.Generaciones (
    Id            INT IDENTITY(1,1) CONSTRAINT PK_AsientosGeneraciones PRIMARY KEY,
    FechaHora     DATETIME2(0)  NOT NULL,
    Usuario       NVARCHAR(100) NOT NULL,
    TipoPlanilla  NVARCHAR(20)  NOT NULL,
    ArchivoOrigen NVARCHAR(260) NOT NULL,
    HashExcel     CHAR(64)      NOT NULL,
    MesDesde      CHAR(7)       NOT NULL,
    MesHasta      CHAR(7)       NOT NULL,
    Parametros    NVARCHAR(MAX) NOT NULL,
    Asientos      INT           NOT NULL,
    Lineas        INT           NOT NULL,
    TotalDebe     DECIMAL(19,2) NOT NULL,
    TotalHaber    DECIMAL(19,2) NOT NULL,
    ArchivoTxt    NVARCHAR(400) NOT NULL,
    HashTxt       CHAR(64)      NOT NULL
);

-- Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Para el aviso de archivo ya generado (A16): se busca por el hash del Excel y después se compara el JSON de parámetros.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AsientosGeneraciones_HashExcel' AND object_id = OBJECT_ID(N'asientos.Generaciones'))
    CREATE INDEX IX_AsientosGeneraciones_HashExcel ON asientos.Generaciones(HashExcel, FechaHora DESC);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AsientosGeneraciones_FechaHora' AND object_id = OBJECT_ID(N'asientos.Generaciones'))
    CREATE INDEX IX_AsientosGeneraciones_FechaHora ON asientos.Generaciones(FechaHora DESC);

-- Fecha: 03/12/2026 - TAREA: 00180 - Linea: 7 - Todas las alertas de esa generación, con quién aceptó las bloqueantes: es lo que el contador necesita para corregir el Excel y la auditoría de lo que se mandó.
IF OBJECT_ID(N'asientos.GeneracionAlertas', N'U') IS NULL
CREATE TABLE asientos.GeneracionAlertas (
    Id           INT IDENTITY(1,1) CONSTRAINT PK_AsientosGeneracionAlertas PRIMARY KEY,
    IdGeneracion INT NOT NULL CONSTRAINT FK_AsientosGeneracionAlertas_Generacion REFERENCES asientos.Generaciones(Id),
    Codigo       VARCHAR(4)     NOT NULL,
    Severidad    VARCHAR(12)    NOT NULL,
    Hoja         NVARCHAR(100)  NULL,
    Mes          CHAR(7)        NULL,
    Asiento      NVARCHAR(100)  NULL,
    Fila         INT            NULL,
    Cuenta       NVARCHAR(300)  NULL,
    Mensaje      NVARCHAR(1000) NOT NULL,
    Resolucion   VARCHAR(20)    NOT NULL,
    Detalle      NVARCHAR(500)  NULL,
    ResueltaPor  NVARCHAR(100)  NULL,
    ResueltaEn   DATETIME2(0)   NULL
);

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_AsientosGeneracionAlertas_Generacion' AND object_id = OBJECT_ID(N'asientos.GeneracionAlertas'))
    CREATE INDEX IX_AsientosGeneracionAlertas_Generacion ON asientos.GeneracionAlertas(IdGeneracion, Codigo);
";
}
