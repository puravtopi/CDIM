-- 014: encrypted SFTP password per package (AES-256-GCM, the key is NOT stored in the database)
CREATE TABLE IF NOT EXISTS PackageSftpCredential (
    ClientPackageId INT           NOT NULL,
    PasswordCipher  VARCHAR(1000) NOT NULL,
    UpdatedAt       DATETIME      NOT NULL,
    UpdatedBy       VARCHAR(100)  NULL,
    PRIMARY KEY (ClientPackageId)
) ENGINE=InnoDB;
