-- 013: remembers the last SFTP connection test of a package
CREATE TABLE IF NOT EXISTS PackageSftpTest (
    ClientPackageId INT           NOT NULL,
    TestedAt        DATETIME      NOT NULL,
    Success         TINYINT(1)    NOT NULL,
    SettingsHash    CHAR(64)      NOT NULL,
    Message         VARCHAR(500)  NULL,
    PRIMARY KEY (ClientPackageId)
) ENGINE=InnoDB;
