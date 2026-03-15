IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217033413_InitialCreate'
)
BEGIN
    CREATE TABLE [Books] (
        [Id] int NOT NULL IDENTITY,
        [Title] nvarchar(100) NOT NULL,
        [Author] nvarchar(100) NOT NULL,
        [ISBN] nvarchar(20) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [Stock] int NOT NULL,
        [ImageUrl] nvarchar(200) NOT NULL,
        [Category] nvarchar(50) NOT NULL,
        [PublishedDate] datetime2 NOT NULL,
        CONSTRAINT [PK_Books] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217033413_InitialCreate'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Author', N'Category', N'Description', N'ISBN', N'ImageUrl', N'Price', N'PublishedDate', N'Stock', N'Title') AND [object_id] = OBJECT_ID(N'[Books]'))
        SET IDENTITY_INSERT [Books] ON;
    EXEC(N'INSERT INTO [Books] ([Id], [Author], [Category], [Description], [ISBN], [ImageUrl], [Price], [PublishedDate], [Stock], [Title])
    VALUES (1, N''F. Scott Fitzgerald'', N''Fiction'', N''A story of decadence and excess, Gatsby explores the darker side of the American Dream.'', N''9780743273565'', N''/images/books/great-gatsby.jpg'', 12.99, ''1925-04-10T00:00:00.0000000'', 15, N''The Great Gatsby''),
    (2, N''Harper Lee'', N''Fiction'', N''A powerful story of racial injustice and the destruction of innocence.'', N''9780061120084'', N''/images/books/mockingbird.jpg'', 10.5, ''1960-07-11T00:00:00.0000000'', 8, N''To Kill a Mockingbird''),
    (3, N''George Orwell'', N''Science Fiction'', N''A dystopian social science fiction novel and cautionary tale.'', N''9780451524935'', N''/images/books/1984.jpg'', 9.99, ''1949-06-08T00:00:00.0000000'', 5, N''1984'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Author', N'Category', N'Description', N'ISBN', N'ImageUrl', N'Price', N'PublishedDate', N'Stock', N'Title') AND [object_id] = OBJECT_ID(N'[Books]'))
        SET IDENTITY_INSERT [Books] OFF;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217033413_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217033413_InitialCreate', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217035305_AddUsersTable'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] int NOT NULL IDENTITY,
        [FullName] nvarchar(100) NOT NULL,
        [Email] nvarchar(150) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [Role] nvarchar(20) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217035305_AddUsersTable'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217035305_AddUsersTable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217035305_AddUsersTable', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217082201_AddIsFirstLoginColumn'
)
BEGIN
    ALTER TABLE [Users] ADD [IsFirstLogin] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217082201_AddIsFirstLoginColumn'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217082201_AddIsFirstLoginColumn', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217153502_AddCartItemsTable'
)
BEGIN
    CREATE TABLE [CartItems] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [Title] nvarchar(500) NOT NULL,
        [Price] decimal(18,2) NOT NULL,
        [ImageUrl] nvarchar(1000) NOT NULL,
        [Quantity] int NOT NULL,
        [AddedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CartItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CartItems_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217153502_AddCartItemsTable'
)
BEGIN
    CREATE INDEX [IX_CartItems_UserId] ON [CartItems] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217153502_AddCartItemsTable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217153502_AddCartItemsTable', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    ALTER TABLE [CartItems] ADD [BookId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [Inventory] (
        [Id] int NOT NULL IDENTITY,
        [BookId] int NOT NULL,
        [Quantity] int NOT NULL,
        CONSTRAINT [PK_Inventory] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Inventory_Books_BookId] FOREIGN KEY ([BookId]) REFERENCES [Books] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [Orders] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [OrderNumber] nvarchar(50) NOT NULL,
        [OrderDate] datetime2 NOT NULL,
        [TotalAmount] decimal(18,2) NOT NULL,
        [PaymentStatus] nvarchar(30) NOT NULL,
        [ShippingStatus] nvarchar(30) NOT NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Orders_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [Invoices] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [InvoiceNumber] nvarchar(50) NOT NULL,
        [InvoiceDate] datetime2 NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Invoices_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [OrderItems] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [BookId] int NULL,
        [BookTitle] nvarchar(500) NOT NULL,
        [ImageUrl] nvarchar(1000) NOT NULL,
        [Quantity] int NOT NULL,
        [Subtotal] decimal(18,2) NOT NULL,
        CONSTRAINT [PK_OrderItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OrderItems_Books_BookId] FOREIGN KEY ([BookId]) REFERENCES [Books] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_OrderItems_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [Payments] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [PaymentDate] datetime2 NOT NULL,
        [Amount] decimal(18,2) NOT NULL,
        [PaymentStatus] nvarchar(30) NOT NULL,
        [PaymentMethod] nvarchar(50) NULL,
        [TransactionId] nvarchar(200) NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Payments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [SupportRequests] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [OrderId] int NULL,
        [TicketNumber] nvarchar(50) NOT NULL,
        [Subject] nvarchar(200) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [Status] nvarchar(30) NOT NULL,
        [Priority] nvarchar(20) NOT NULL,
        [CreatedDate] datetime2 NOT NULL,
        [ResolvedDate] datetime2 NULL,
        CONSTRAINT [PK_SupportRequests] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_SupportRequests_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]),
        CONSTRAINT [FK_SupportRequests_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE TABLE [TicketReplies] (
        [Id] int NOT NULL IDENTITY,
        [TicketId] int NOT NULL,
        [Author] nvarchar(100) NOT NULL,
        [AuthorRole] nvarchar(20) NOT NULL,
        [Message] nvarchar(2000) NOT NULL,
        [CreatedDate] datetime2 NOT NULL,
        CONSTRAINT [PK_TicketReplies] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_TicketReplies_SupportRequests_TicketId] FOREIGN KEY ([TicketId]) REFERENCES [SupportRequests] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_CartItems_BookId] ON [CartItems] ([BookId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Inventory_BookId] ON [Inventory] ([BookId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_Invoices_OrderId] ON [Invoices] ([OrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_OrderItems_BookId] ON [OrderItems] ([BookId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_OrderItems_OrderId] ON [OrderItems] ([OrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_Orders_UserId] ON [Orders] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_Payments_OrderId] ON [Payments] ([OrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_SupportRequests_OrderId] ON [SupportRequests] ([OrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_SupportRequests_UserId] ON [SupportRequests] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    CREATE INDEX [IX_TicketReplies_TicketId] ON [TicketReplies] ([TicketId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    ALTER TABLE [CartItems] ADD CONSTRAINT [FK_CartItems_Books_BookId] FOREIGN KEY ([BookId]) REFERENCES [Books] ([Id]) ON DELETE SET NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217154402_AlignWithERD'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217154402_AlignWithERD', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217173502_AddSystemSettings'
)
BEGIN
    CREATE TABLE [SystemSettings] (
        [Id] int NOT NULL IDENTITY,
        [Key] nvarchar(100) NOT NULL,
        [Value] nvarchar(2000) NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_SystemSettings] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217173502_AddSystemSettings'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217173502_AddSystemSettings', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217202458_AddAuditLogs'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NULL,
        [UserEmail] nvarchar(150) NOT NULL,
        [UserRole] nvarchar(30) NOT NULL,
        [Action] nvarchar(50) NOT NULL,
        [Module] nvarchar(50) NOT NULL,
        [Details] nvarchar(500) NOT NULL,
        [IpAddress] nvarchar(50) NOT NULL,
        [Timestamp] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AuditLogs_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217202458_AddAuditLogs'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_UserId] ON [AuditLogs] ([UserId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260217202458_AddAuditLogs'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260217202458_AddAuditLogs', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [Users] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [SupportRequests] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    DECLARE @var0 sysname;
    SELECT @var0 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'PaymentStatus');
    IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT [' + @var0 + '];');
    ALTER TABLE [Payments] ALTER COLUMN [PaymentStatus] nvarchar(50) NOT NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    DECLARE @var1 sysname;
    SELECT @var1 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'PaymentMethod');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT [' + @var1 + '];');
    ALTER TABLE [Payments] ALTER COLUMN [PaymentMethod] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [Payments] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [Orders] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [Invoices] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    ALTER TABLE [Books] ADD [IsArchived] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    EXEC(N'UPDATE [Books] SET [IsArchived] = CAST(0 AS bit)
    WHERE [Id] = 1;
    SELECT @@ROWCOUNT');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    EXEC(N'UPDATE [Books] SET [IsArchived] = CAST(0 AS bit)
    WHERE [Id] = 2;
    SELECT @@ROWCOUNT');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    EXEC(N'UPDATE [Books] SET [IsArchived] = CAST(0 AS bit)
    WHERE [Id] = 3;
    SELECT @@ROWCOUNT');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260219151734_AddIsArchivedToAllEntities'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260219151734_AddIsArchivedToAllEntities', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220055613_RemoveTransactionIdAddAttachmentPath'
)
BEGIN
    DECLARE @var2 sysname;
    SELECT @var2 = [d].[name]
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'TransactionId');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT [' + @var2 + '];');
    ALTER TABLE [Payments] DROP COLUMN [TransactionId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220055613_RemoveTransactionIdAddAttachmentPath'
)
BEGIN
    ALTER TABLE [SupportRequests] ADD [AttachmentPath] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220055613_RemoveTransactionIdAddAttachmentPath'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260220055613_RemoveTransactionIdAddAttachmentPath', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220063828_AddInventoryStatusView'
)
BEGIN
    DROP VIEW IF EXISTS [dbo].[View_InventoryStatus];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220063828_AddInventoryStatusView'
)
BEGIN

    CREATE VIEW [dbo].[View_InventoryStatus] AS
    SELECT
        b.Id        AS BookId,
        b.Title,
        b.Author,
        b.ISBN,
        b.Category,
        b.Price,
        b.Stock     AS StocksLeft,
        b.ImageUrl,
        ISNULL(SUM(oi.Quantity), 0) AS TotalSold,
        CASE
            WHEN b.Stock = 0  THEN 'Out of Stock'
            WHEN b.Stock <= 5 THEN 'Low Stock'
            ELSE 'In Stock'
        END AS [Status]
    FROM Books b
    LEFT JOIN OrderItems oi ON b.Id = oi.BookId
    WHERE b.IsArchived = 0
    GROUP BY b.Id, b.Title, b.Author, b.ISBN, b.Category, b.Price, b.Stock, b.ImageUrl;

END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220063828_AddInventoryStatusView'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260220063828_AddInventoryStatusView', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220070001_AddShippedDeliveredDates'
)
BEGIN
    ALTER TABLE [Orders] ADD [DeliveredDate] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220070001_AddShippedDeliveredDates'
)
BEGIN
    ALTER TABLE [Orders] ADD [ShippedDate] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220070001_AddShippedDeliveredDates'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260220070001_AddShippedDeliveredDates', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220072734_RefreshInventoryStatusView'
)
BEGIN
    DROP VIEW IF EXISTS [dbo].[View_InventoryStatus];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220072734_RefreshInventoryStatusView'
)
BEGIN

    CREATE VIEW [dbo].[View_InventoryStatus] AS
    SELECT
        b.Id        AS BookId,
        b.Title,
        b.Author,
        b.ISBN,
        b.Category,
        b.Price,
        b.Stock     AS StocksLeft,
        b.ImageUrl,
        ISNULL(SUM(oi.Quantity), 0) AS TotalSold,
        CASE
            WHEN b.Stock = 0  THEN 'Out of Stock'
            WHEN b.Stock <= 5 THEN 'Low Stock'
            ELSE 'In Stock'
        END AS [Status]
    FROM Books b
    LEFT JOIN OrderItems oi ON b.Id = oi.BookId
    WHERE b.IsArchived = 0
    GROUP BY b.Id, b.Title, b.Author, b.ISBN, b.Category, b.Price, b.Stock, b.ImageUrl;

END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260220072734_RefreshInventoryStatusView'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260220072734_RefreshInventoryStatusView', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[Users].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[SupportRequests].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[Payments].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[Orders].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[Invoices].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    EXEC sp_rename N'[Books].[IsArchived]', N'IsActive', N'COLUMN';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE Users SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE SupportRequests SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE Payments SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE Orders SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE Invoices SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    UPDATE Books SET IsActive = 1 - IsActive
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260223135011_RenameIsArchivedToIsActive'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260223135011_RenameIsArchivedToIsActive', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns'
)
BEGIN
    ALTER TABLE [SupportRequests] ADD [Message] nvarchar(2000) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns'
)
BEGIN
    ALTER TABLE [SupportRequests] ADD [StaffReply] nvarchar(2000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns'
)
BEGIN

                    UPDATE SupportRequests
                    SET Message = ISNULL(NULLIF(Message, ''), Description);
                
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns'
)
BEGIN

                    UPDATE SupportRequests
                    SET Status = CASE
                        WHEN Status = 'Open' THEN 'Pending'
                        WHEN Status = 'In Progress' THEN 'Replied'
                        WHEN Status = 'Resolved' THEN 'Closed'
                        ELSE Status
                    END;
                
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260226135525_AddSupportRequestMessageAndStaffReplyColumns', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226163416_AddUserPasswordResetFields'
)
BEGIN
    ALTER TABLE [Users] ADD [PasswordResetRequestedAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226163416_AddUserPasswordResetFields'
)
BEGIN
    ALTER TABLE [Users] ADD [PasswordResetToken] nvarchar(120) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226163416_AddUserPasswordResetFields'
)
BEGIN
    ALTER TABLE [Users] ADD [PasswordResetTokenExpiresAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260226163416_AddUserPasswordResetFields'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260226163416_AddUserPasswordResetFields', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260227172148_AddReturnCancellationRefundWorkflow'
)
BEGIN
    ALTER TABLE [SupportRequests] ADD [IsViewed] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260227172148_AddReturnCancellationRefundWorkflow'
)
BEGIN
    ALTER TABLE [Orders] ADD [InventoryReversed] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260227172148_AddReturnCancellationRefundWorkflow'
)
BEGIN
    ALTER TABLE [Orders] ADD [InventorySynced] bit NOT NULL DEFAULT CAST(0 AS bit);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260227172148_AddReturnCancellationRefundWorkflow'
)
BEGIN
    ALTER TABLE [Invoices] ADD [InvoiceStatus] nvarchar(30) NOT NULL DEFAULT N'';
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260227172148_AddReturnCancellationRefundWorkflow'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260227172148_AddReturnCancellationRefundWorkflow', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301134512_AddCancellationReasonToOrders'
)
BEGIN
    ALTER TABLE [Orders] ADD [CancellationReason] nvarchar(1000) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301134512_AddCancellationReasonToOrders'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260301134512_AddCancellationReasonToOrders', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301152500_AddDamagedInventoryWorkflow'
)
BEGIN
    CREATE TABLE [DamagedInventory] (
        [Id] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [OrderItemId] int NULL,
        [BookId] int NULL,
        [TicketId] int NULL,
        [BookTitle] nvarchar(500) NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPrice] decimal(18,2) NOT NULL,
        [Reason] nvarchar(200) NOT NULL,
        [LoggedAt] datetime2 NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_DamagedInventory] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_DamagedInventory_Books_BookId] FOREIGN KEY ([BookId]) REFERENCES [Books] ([Id]) ON DELETE SET NULL,
        CONSTRAINT [FK_DamagedInventory_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_DamagedInventory_SupportRequests_TicketId] FOREIGN KEY ([TicketId]) REFERENCES [SupportRequests] ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301152500_AddDamagedInventoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_DamagedInventory_BookId] ON [DamagedInventory] ([BookId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301152500_AddDamagedInventoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_DamagedInventory_OrderId] ON [DamagedInventory] ([OrderId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301152500_AddDamagedInventoryWorkflow'
)
BEGIN
    CREATE INDEX [IX_DamagedInventory_TicketId] ON [DamagedInventory] ([TicketId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260301152500_AddDamagedInventoryWorkflow'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260301152500_AddDamagedInventoryWorkflow', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307095332_AddRoleModuleAccessTable'
)
BEGIN
    ALTER TABLE [DamagedInventory] DROP CONSTRAINT [FK_DamagedInventory_SupportRequests_TicketId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307095332_AddRoleModuleAccessTable'
)
BEGIN
    CREATE TABLE [RoleModuleAccesses] (
        [Id] int NOT NULL IDENTITY,
        [Role] nvarchar(20) NOT NULL,
        [ModuleKey] nvarchar(100) NOT NULL,
        [IsEnabled] bit NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_RoleModuleAccesses] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307095332_AddRoleModuleAccessTable'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RoleModuleAccesses_Role_ModuleKey] ON [RoleModuleAccesses] ([Role], [ModuleKey]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307095332_AddRoleModuleAccessTable'
)
BEGIN
    ALTER TABLE [DamagedInventory] ADD CONSTRAINT [FK_DamagedInventory_SupportRequests_TicketId] FOREIGN KEY ([TicketId]) REFERENCES [SupportRequests] ([Id]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307095332_AddRoleModuleAccessTable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260307095332_AddRoleModuleAccessTable', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307102957_AddInventoryThresholdAndLastUpdated'
)
BEGIN
    ALTER TABLE [Inventory] ADD [LastUpdated] datetime2 NOT NULL DEFAULT (GETUTCDATE());
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307102957_AddInventoryThresholdAndLastUpdated'
)
BEGIN
    ALTER TABLE [Inventory] ADD [LowStockThreshold] int NOT NULL DEFAULT 5;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307102957_AddInventoryThresholdAndLastUpdated'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260307102957_AddInventoryThresholdAndLastUpdated', N'8.0.3');
END;
GO

COMMIT;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307131138_AddCustomerAddressesTable'
)
BEGIN
    CREATE TABLE [CustomerAddresses] (
        [Id] int NOT NULL IDENTITY,
        [UserId] int NOT NULL,
        [Label] nvarchar(60) NOT NULL,
        [RecipientName] nvarchar(120) NOT NULL,
        [AddressLine1] nvarchar(220) NOT NULL,
        [AddressLine2] nvarchar(220) NOT NULL,
        [City] nvarchar(120) NOT NULL,
        [PostalCode] nvarchar(20) NOT NULL,
        [PhoneNumber] nvarchar(20) NOT NULL,
        [IsDefault] bit NOT NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CustomerAddresses] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_CustomerAddresses_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307131138_AddCustomerAddressesTable'
)
BEGIN
    CREATE INDEX [IX_CustomerAddresses_UserId_IsActive] ON [CustomerAddresses] ([UserId], [IsActive]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20260307131138_AddCustomerAddressesTable'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20260307131138_AddCustomerAddressesTable', N'8.0.3');
END;
GO

COMMIT;
GO

