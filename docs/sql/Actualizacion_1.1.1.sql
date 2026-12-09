-- Fecha: 08/12/2026 - TAREA: 00267 - Linea: 2 - Actualización a la versión 1.1.1 de Conciliador Contable.
-- La 1.1.1 NO cambia el esquema de SQL Server: es una corrección de la homologación en la importación (TAREA 00265), todo en código.
-- Este script sólo deja registrada la versión.
-- Idempotente: se puede correr más de una vez. Hace falta únicamente si el usuario SQL con el que corre la aplicación no puede escribir en dbo
-- (la aplicación registra la versión sola al arrancar; si no puede, avisa en el ingreso y en api/version con el nombre de este script).
-- No lleva «:ON ERROR EXIT» a propósito, para que se pueda correr también desde SSMS: si el CREATE TABLE fallara, el INSERT falla igual porque
-- la tabla no existiría, así que no puede quedar una versión registrada sin la tabla.
-- Base: alvesu.
--
-- APARTE, y sólo para una base que ya tenía el bug: la 1.1.1 corrige el código, pero no los movimientos que la importación ya homologó mal.
-- El único caso detectado está en docs/sql/Correccion_00265_Movimiento_167016.sql, que ya se corrió sobre alvesu el 08/12/2026. En otra base,
-- la consulta que lista los sospechosos está al pie de este archivo, comentada.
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

-- Registra la 1.1.1 salvo que la base ya esté en esa versión o en una posterior (se compara por número, no por texto).
IF NOT EXISTS (SELECT 1 FROM dbo.VersionSistema WHERE Mayor > 1 OR (Mayor = 1 AND Menor > 1) OR (Mayor = 1 AND Menor = 1 AND Parche >= 1))
    INSERT dbo.VersionSistema (Version, Mayor, Menor, Parche, Aplicacion) VALUES ('1.1.1', 1, 1, 1, N'Actualizacion_1.1.1.sql');
GO

SELECT TOP 5 Version, FechaHora, Aplicacion FROM dbo.VersionSistema ORDER BY Id DESC;
GO

/* --------------------------------------------------------------------------------------------------------------------
   Movimientos que la importación vieja pudo haber homologado contra la descripción en vez del concepto. Sólo informa;
   no corrige nada. Son candidatos a revisar, no necesariamente errores: en los perfiles donde el concepto venía en una
   columna inútil, el match por descripción era el que acertaba.

SELECT m.Id, a.IdPerfilBanco, p.NombreBanco, m.ConceptoOriginal, m.DescripcionOriginal, m.ConceptoEstandar
FROM bancos.MovimientosArchivo m
JOIN bancos.ArchivosImportados a ON a.Id = m.IdArchivo
JOIN bancos.PerfilesBanco p ON p.Id = a.IdPerfilBanco AND p.EsCodigo = 0 AND p.ColumnaConcepto <> p.ColumnaDescripcion
CROSS APPLY (SELECT TOP 1 h.ValorOriginal FROM bancos.HomologacionConceptos h
             WHERE h.IdPerfilBanco = a.IdPerfilBanco AND m.DescripcionOriginal LIKE '%' + h.ValorOriginal + '%'
             ORDER BY h.ValorOriginal DESC) clave
WHERE m.ConceptoOriginal NOT LIKE '%' + clave.ValorOriginal + '%'
ORDER BY m.Id DESC;
-------------------------------------------------------------------------------------------------------------------- */
