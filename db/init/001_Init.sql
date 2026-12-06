-- db/init/001_Init.sql
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF DB_ID(N'ChatBlazor') IS NULL
BEGIN
    CREATE DATABASE [ChatBlazor];
END
GO

USE [ChatBlazor];
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users (
        Id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
        UserName           NVARCHAR(64)     NOT NULL,
        NormalizedUserName NVARCHAR(64)     NOT NULL,
        Email              NVARCHAR(256)    NOT NULL,
        NormalizedEmail    NVARCHAR(256)    NOT NULL,
        PasswordHash       NVARCHAR(512)    NOT NULL,
        CreatedAt          DATETIME2(3)     NOT NULL CONSTRAINT DF_Users_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    CREATE UNIQUE INDEX UX_Users_NormalizedUserName ON dbo.Users (NormalizedUserName);
    CREATE UNIQUE INDEX UX_Users_NormalizedEmail    ON dbo.Users (NormalizedEmail);
END
GO

IF OBJECT_ID(N'dbo.RefreshTokens', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.RefreshTokens (
        Id        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_RefreshTokens PRIMARY KEY,
        UserId    UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_RefreshTokens_Users FOREIGN KEY REFERENCES dbo.Users(Id) ON DELETE CASCADE,
        TokenHash CHAR(64)         NOT NULL,
        ExpiresAt DATETIME2(3)     NOT NULL,
        CreatedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_RefreshTokens_CreatedAt DEFAULT SYSUTCDATETIME(),
        RevokedAt DATETIME2(3)     NULL
    );

    CREATE UNIQUE INDEX UX_RefreshTokens_TokenHash ON dbo.RefreshTokens (TokenHash);
    CREATE INDEX IX_RefreshTokens_UserId           ON dbo.RefreshTokens (UserId);
END
GO

IF OBJECT_ID(N'dbo.Chats', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Chats (
        Id        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_Chats PRIMARY KEY,
        IsGroup   BIT              NOT NULL CONSTRAINT DF_Chats_IsGroup DEFAULT 0,
        Name      NVARCHAR(100)    NULL,
        DirectKey NVARCHAR(80)     NULL,
        CreatedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_Chats_CreatedAt DEFAULT SYSUTCDATETIME()
    );
END
GO

-- Gwarancja unikalnosci czatu 1-na-1 niezaleznie od kolejnosci wywolan
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Chats_DirectKey' AND object_id = OBJECT_ID(N'dbo.Chats'))
BEGIN
    CREATE UNIQUE INDEX UX_Chats_DirectKey ON dbo.Chats (DirectKey) WHERE DirectKey IS NOT NULL;
END
GO

IF OBJECT_ID(N'dbo.ChatParticipants', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChatParticipants (
        ChatId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ChatParticipants_Chats FOREIGN KEY REFERENCES dbo.Chats(Id) ON DELETE CASCADE,
        UserId   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ChatParticipants_Users FOREIGN KEY REFERENCES dbo.Users(Id) ON DELETE CASCADE,
        JoinedAt DATETIME2(3)     NOT NULL CONSTRAINT DF_ChatParticipants_JoinedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ChatParticipants PRIMARY KEY (ChatId, UserId)
    );

    CREATE INDEX IX_ChatParticipants_UserId_ChatId ON dbo.ChatParticipants (UserId, ChatId);
END
GO

IF OBJECT_ID(N'dbo.Messages', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Messages (
        Id        BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Messages PRIMARY KEY,
        ChatId    UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Messages_Chats FOREIGN KEY REFERENCES dbo.Chats(Id) ON DELETE CASCADE,
        SenderId  UNIQUEIDENTIFIER     NOT NULL CONSTRAINT FK_Messages_Users FOREIGN KEY REFERENCES dbo.Users(Id),
        Content   NVARCHAR(4000)       NOT NULL,
        CreatedAt DATETIME2(3)         NOT NULL CONSTRAINT DF_Messages_CreatedAt DEFAULT SYSUTCDATETIME()
    );

    -- Pod paginacje kursorowa (WHERE ChatId = @ChatId AND Id < @BeforeId) i OUTER APPLY ostatniej wiadomosci
    CREATE INDEX IX_Messages_ChatId_IdDesc ON dbo.Messages (ChatId, Id DESC) INCLUDE (SenderId, Content, CreatedAt);
END
GO
