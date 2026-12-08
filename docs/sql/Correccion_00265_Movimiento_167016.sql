-- Fecha: 08/12/2026 - TAREA: 00265 - Linea: 3 - Corregir el movimiento que la importación homologó mal
--
-- Qué pasó: la importación homologaba contra la descripción (en GALICIA, «Leyendas Adicionales 1»)
-- mientras el resto del sistema homologa contra el concepto. La regla «Iva» del perfil GALICIA pegó
-- dentro de «COOPERATIVA AGRICOLA MIXTA DE» y el movimiento 167016 —un pago a proveedores— quedó
-- como IVA 21 / 2.01.04.005 desde el INSERT. Como no quedó pendiente, la pasada de homologación
-- posterior no lo volvió a mirar, y como el historial se escribe con un trigger AFTER UPDATE,
-- tampoco quedó rastro.
--
-- El código ya está corregido (ImportacionService y HomologacionMatcher, TAREA 00265): esto arregla
-- el único dato que alcanzó a quedar mal. Un barrido sobre toda la base no encontró otro caso vivo.
--
-- Idempotente: si el movimiento ya está corregido, no hace nada y lo informa.
-- Deja su fila en bancos.MovimientosArchivoHistorial con Origen = 'Corrección 00265'.

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Id          INT           = 167016;
DECLARE @Concepto    NVARCHAR(400) = N'PROVEEDORES';   -- el que resuelve la regla «Transf. A Proveedores»
DECLARE @Cuenta      NVARCHAR(400) = N'2.01.01.001';   -- la cuenta de PROVEEDORES, igual que sus vecinos
DECLARE @MalConcepto NVARCHAR(400) = N'IVA 21';
DECLARE @MalCuenta   NVARCHAR(400) = N'2.01.04.005';

-- Fecha: 08/12/2026 - TAREA: 00265 - Linea: 3 - Revisión 1, hallazgo 1: se exige el estado errado COMPLETO
-- Si alguien ya tocó el ConceptoFinal o la cuenta a mano, esto no es el caso que vino a arreglar y no se pisa nada.
-- La condición se repite en el WHERE del UPDATE y la transacción es SERIALIZABLE, así que entre el chequeo y la
-- escritura no se puede colar otra corrección.
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;

-- El trigger del historial lee estas dos claves: sin ellas la fila quedaría como 'Desconocido'.
EXEC sp_set_session_context @key = N'origen',  @value = N'Corrección 00265';
EXEC sp_set_session_context @key = N'usuario', @value = N'Corrección 00265';

BEGIN TRAN;

    IF NOT EXISTS (SELECT 1 FROM bancos.MovimientosArchivo
                   WHERE Id = @Id AND ConceptoOriginal = N'Transf. A Proveedores'
                     AND ConceptoEstandar = @MalConcepto AND ConceptoFinal = @MalConcepto
                     AND ISNULL(CuentaFinal, N'') = @MalCuenta)
    BEGIN
        ROLLBACK TRAN;
        PRINT 'El movimiento 167016 no está en el estado que esta corrección arregla (¿ya se corrigió, o lo editaron a mano?). No se tocó nada.';
        RETURN;
    END

    -- Mismas protecciones que usa el UPDATE de la aplicación: archivo blindado y movimiento apareado.
    IF EXISTS (SELECT 1 FROM bancos.MovimientosArchivo m
               JOIN bancos.ArchivosImportados a ON a.Id = m.IdArchivo
               WHERE m.Id = @Id AND a.Blindado = 1)
    BEGIN
        ROLLBACK TRAN;
        RAISERROR('El archivo del movimiento 167016 está blindado: desblindalo antes de correr esta corrección.', 16, 1);
        RETURN;
    END

    -- Apareado en una conciliación no se reescribe: si llegara a estarlo, hay que desaparearlo primero.
    IF EXISTS (SELECT 1 FROM bancos.ConciliacionPares WHERE IdMovimientoProcesado = @Id)
       OR EXISTS (SELECT 1 FROM bancos.ConciliacionInternaPares WHERE IdMovimientoA = @Id OR IdMovimientoB = @Id)
    BEGIN
        ROLLBACK TRAN;
        RAISERROR('El movimiento 167016 está apareado en una conciliación: desaparealo antes de correr esta corrección.', 16, 1);
        RETURN;
    END

    UPDATE bancos.MovimientosArchivo
       SET ConceptoEstandar = @Concepto,
           ConceptoFinal    = @Concepto,
           CuentaFinal      = @Cuenta
     WHERE Id = @Id
       AND ConceptoEstandar = @MalConcepto
       AND ConceptoFinal    = @MalConcepto
       AND ISNULL(CuentaFinal, N'') = @MalCuenta;

    IF @@ROWCOUNT <> 1
    BEGIN
        ROLLBACK TRAN;
        RAISERROR('La corrección no escribió exactamente una fila: se deshizo.', 16, 1);
        RETURN;
    END

COMMIT TRAN;

SELECT Id, ConceptoOriginal, DescripcionOriginal, ConceptoEstandar, ConceptoFinal, CuentaFinal
  FROM bancos.MovimientosArchivo WHERE Id = @Id;

SELECT Id, Campo, ValorAnterior, ValorNuevo, Origen, Usuario, Fecha
  FROM bancos.MovimientosArchivoHistorial WHERE IdMovimiento = @Id ORDER BY Id;
