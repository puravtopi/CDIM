-- 012: Change History for Package Configuration
CREATE TABLE IF NOT EXISTS PackageChangeHistory (
    ChangeId        INT           NOT NULL AUTO_INCREMENT,
    ClientPackageId INT           NOT NULL,
    VersionNo       INT           NOT NULL,
    ChangedAt       DATETIME      NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ChangedBy       VARCHAR(150)  NOT NULL,
    Summary         VARCHAR(1000) NOT NULL,
    Details         TEXT          NULL,
    PRIMARY KEY (ChangeId),
    KEY IX_PackageChangeHistory_Pkg (ClientPackageId, VersionNo)
) ENGINE=InnoDB;
