/*
BookEase hosted DB data import template
--------------------------------------
Use this in WebMSSQL on your hosted database.

Flow:
1) Run your schema update first (EF migrations / deploy-idempotent.sql).
2) Open this file and keep the disable/enable wrappers.
3) Paste your generated INSERT statements in the marked section.
4) Execute as one script.
*/

SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    /* Disable FK/check constraints on dependent tables */
    ALTER TABLE dbo.Inventory NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.CustomerAddresses NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Orders NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.CartItems NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.OrderItems NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Invoices NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Payments NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.SupportRequests NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.TicketReplies NOCHECK CONSTRAINT ALL;
    ALTER TABLE dbo.DamagedInventory NOCHECK CONSTRAINT ALL;

    /*
    ============================================================
    PASTE DATA INSERTS HERE (from SSMS Generate Scripts output)
    ============================================================

    Recommended table order:
      1) dbo.Users
      2) dbo.SystemSettings
      3) dbo.Books
      4) dbo.Inventory
      5) dbo.CustomerAddresses
      6) dbo.Orders
      7) dbo.CartItems
      8) dbo.OrderItems
      9) dbo.Invoices
     10) dbo.Payments
     11) dbo.SupportRequests
     12) dbo.TicketReplies
     13) dbo.DamagedInventory
     14) dbo.RoleModuleAccesses
     15) dbo.AuditLogs

    Notes:
    - If INSERT includes explicit identity IDs, keep generated
      SET IDENTITY_INSERT ON/OFF blocks from SSMS script.
    - Usually do not import dbo.__EFMigrationsHistory data manually.
    */

    /* Re-enable constraints and validate existing rows */
    ALTER TABLE dbo.Inventory WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.CustomerAddresses WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Orders WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.CartItems WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.OrderItems WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Invoices WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.Payments WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.SupportRequests WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.TicketReplies WITH CHECK CHECK CONSTRAINT ALL;
    ALTER TABLE dbo.DamagedInventory WITH CHECK CHECK CONSTRAINT ALL;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    DECLARE @ErrorMessage NVARCHAR(4000) = ERROR_MESSAGE();
    DECLARE @ErrorLine INT = ERROR_LINE();
    DECLARE @ErrorNumber INT = ERROR_NUMBER();

    RAISERROR('Import failed. Error %d at line %d: %s', 16, 1, @ErrorNumber, @ErrorLine, @ErrorMessage);
END CATCH;
