-- Upgrade a production format-12 vault to format 13 inside the migration transaction.

CREATE TABLE "CriticalControlIngress" (
    "EnvelopeHash" BLOB NOT NULL PRIMARY KEY CHECK(length("EnvelopeHash") = 32),
    "UserId" TEXT NOT NULL,
    "OperationId" TEXT NOT NULL,
    "OperationHash" BLOB NOT NULL CHECK(length("OperationHash") = 32),
    "TransportPeerDeviceId" TEXT NOT NULL,
    "EnvelopePayload" BLOB NOT NULL CHECK(length("EnvelopePayload") BETWEEN 1 AND 4194304)
);

CREATE INDEX "IX_CriticalControlIngress_UserId" ON "CriticalControlIngress" ("UserId", "OperationId");

CREATE TABLE "RevocationReceiptEvidence" (
    "OperationId" TEXT NOT NULL PRIMARY KEY,
    "UserId" TEXT NOT NULL,
    "OperationHash" BLOB NOT NULL CHECK(length("OperationHash") = 32),
    "EnvelopePayload" BLOB NOT NULL,
    "AuthorizationPayload" BLOB NOT NULL,
    "HistoryResetBlocked" INTEGER NOT NULL,
    "HasReceiptConflict" INTEGER NOT NULL,
    "MembershipProofPayload" BLOB NOT NULL
);

CREATE INDEX "IX_RevocationReceiptEvidence_UserId" ON "RevocationReceiptEvidence" ("UserId");

CREATE TABLE "RevocationDeliveryReceipts" (
    "OperationId" TEXT NOT NULL,
    "RecipientDeviceId" TEXT NOT NULL,
    "RecipientOriginInstanceId" TEXT NOT NULL,
    "RecipientAuthorizationId" TEXT NOT NULL,
    "Kind" INTEGER NOT NULL CHECK("Kind" IN (1, 2, 3)),
    "AttestedReceiptHash" BLOB NOT NULL CHECK(("Kind" = 3 AND length("AttestedReceiptHash") = 32) OR ("Kind" IN (1, 2) AND length("AttestedReceiptHash") = 0)),
    "UserId" TEXT NOT NULL,
    "ReceiptHash" BLOB NOT NULL CHECK(length("ReceiptHash") = 32),
    "Payload" BLOB NOT NULL CHECK(length("Payload") BETWEEN 1 AND 2048),
    PRIMARY KEY ("OperationId", "RecipientDeviceId", "RecipientOriginInstanceId", "RecipientAuthorizationId", "Kind", "AttestedReceiptHash")
);

CREATE INDEX "IX_RevocationDeliveryReceipts_UserId" ON "RevocationDeliveryReceipts" ("UserId", "OperationId");

CREATE INDEX "IX_RevocationDeliveryReceipts_Recipient" ON "RevocationDeliveryReceipts" ("RecipientDeviceId", "RecipientOriginInstanceId", "RecipientAuthorizationId");

CREATE TABLE "RevocationEvidenceDebts" (
    "OperationId" TEXT NOT NULL,
    "PeerDeviceId" TEXT NOT NULL,
    "PeerOriginInstanceId" TEXT NOT NULL,
    "PeerAuthorizationId" TEXT NOT NULL,
    "ReceiptHash" BLOB NOT NULL CHECK(length("ReceiptHash") = 32),
    PRIMARY KEY ("OperationId", "PeerDeviceId", "PeerOriginInstanceId", "PeerAuthorizationId", "ReceiptHash")
);

CREATE INDEX "IX_RevocationEvidenceDebts_Peer" ON "RevocationEvidenceDebts" ("PeerDeviceId", "PeerOriginInstanceId");

ALTER TABLE "UserSyncSnapshots" RENAME TO "UserSyncSnapshots_Format12";

CREATE TABLE "UserSyncSnapshots" (
    "Id" TEXT NOT NULL,
    "ConflictingEnvelopePayload" BLOB NULL,
    "ConflictingSnapshotHash" BLOB NULL,
    "CreatedAtUtc" TEXT NOT NULL,
    "EnvelopePayload" BLOB NOT NULL,
    "LastReceivedFromDeviceId" TEXT NULL,
    "MembershipEpoch" INTEGER NOT NULL,
    "OriginDeviceId" TEXT NOT NULL,
    "OriginInstanceId" TEXT NOT NULL,
    "OriginRevision" INTEGER NOT NULL,
    "OriginSignPublicKey" BLOB NOT NULL,
    "OriginSignature" BLOB NOT NULL,
    "QuarantineReason" TEXT NULL,
    "ReceivedAtUtc" TEXT NOT NULL,
    "SnapshotHash" BLOB NOT NULL,
    "Status" INTEGER NOT NULL,
    "UserId" TEXT NOT NULL,
    "UserKeyEpoch" INTEGER NOT NULL,
    CONSTRAINT "PK_UserSyncSnapshots" PRIMARY KEY ("Id")
);

INSERT INTO "UserSyncSnapshots" ("Id", "ConflictingSnapshotHash", "CreatedAtUtc", "EnvelopePayload", "LastReceivedFromDeviceId", "MembershipEpoch", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "OriginSignPublicKey", "OriginSignature", "QuarantineReason", "ReceivedAtUtc", "SnapshotHash", "Status", "UserId", "UserKeyEpoch")
SELECT "Id", "ConflictingSnapshotHash", "CreatedAtUtc", "EnvelopePayload", "LastReceivedFromDeviceId", "MembershipEpoch", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "OriginSignPublicKey", "OriginSignature", "QuarantineReason", "ReceivedAtUtc", "SnapshotHash", "Status", "UserId", "UserKeyEpoch"
FROM "UserSyncSnapshots_Format12";

ALTER TABLE "UserRevisionKnowledge" RENAME TO "UserRevisionKnowledge_Format12";

CREATE TABLE "UserRevisionKnowledge" (
    "UserId" TEXT NOT NULL,
    "OriginDeviceId" TEXT NOT NULL,
    "OriginInstanceId" TEXT NOT NULL,
    "UserKeyEpoch" INTEGER NOT NULL,
    "HighestMergedRevision" INTEGER NOT NULL,
    "HighestStoredRevision" INTEGER NOT NULL,
    "HighestStoredSnapshotHash" BLOB NOT NULL,
    "LastUpdatedAtUtc" TEXT NOT NULL,
    CONSTRAINT "PK_UserRevisionKnowledge" PRIMARY KEY ("UserId", "OriginDeviceId", "OriginInstanceId", "UserKeyEpoch")
);

INSERT INTO "UserRevisionKnowledge" ("UserId", "OriginDeviceId", "OriginInstanceId", "UserKeyEpoch", "HighestMergedRevision", "HighestStoredRevision", "HighestStoredSnapshotHash", "LastUpdatedAtUtc")
SELECT "UserId", "OriginDeviceId", "OriginInstanceId", "UserKeyEpoch", "HighestMergedRevision", "HighestStoredRevision", "HighestStoredSnapshotHash", "LastUpdatedAtUtc"
FROM "UserRevisionKnowledge_Format12";

ALTER TABLE "UserSyncFaults" RENAME TO "UserSyncFaults_Format12";

CREATE TABLE "UserSyncFaults" (
    "Id" TEXT NOT NULL,
    "AffectedComponent" TEXT NOT NULL,
    "BlocksGarbageCollection" INTEGER NOT NULL,
    "BlocksLifecycle" INTEGER NOT NULL,
    "BlocksLogin" INTEGER NOT NULL,
    "BlocksMerge" INTEGER NOT NULL,
    "BlocksPublishing" INTEGER NOT NULL,
    "ConflictingHash" BLOB NOT NULL,
    "DiagnosticCode" TEXT NOT NULL,
    "ExpectedHash" BLOB NOT NULL,
    "FirstDetectedAtUtc" TEXT NOT NULL,
    "KeyEpoch" INTEGER NULL,
    "Kind" INTEGER NOT NULL,
    "LastDetectedAtUtc" TEXT NOT NULL,
    "LastRecoveryAttemptAtUtc" TEXT NULL,
    "MembershipEpoch" INTEGER NULL,
    "NextRecoveryAttemptAtUtc" TEXT NULL,
    "ObservedHash" BLOB NOT NULL,
    "OriginDeviceId" TEXT NULL,
    "OriginInstanceId" TEXT NULL,
    "OriginRevision" INTEGER NULL,
    "RecoveredAtUtc" TEXT NULL,
    "RecoveryAttemptCount" INTEGER NOT NULL,
    "Scope" INTEGER NOT NULL,
    "Status" INTEGER NOT NULL,
    "SupersedingRevision" INTEGER NULL,
    "UserId" TEXT NOT NULL,
    CONSTRAINT "PK_UserSyncFaults" PRIMARY KEY ("Id")
);

INSERT INTO "UserSyncFaults" ("Id", "AffectedComponent", "BlocksGarbageCollection", "BlocksLifecycle", "BlocksLogin", "BlocksMerge", "BlocksPublishing", "ConflictingHash", "DiagnosticCode", "ExpectedHash", "FirstDetectedAtUtc", "KeyEpoch", "Kind", "LastDetectedAtUtc", "LastRecoveryAttemptAtUtc", "MembershipEpoch", "NextRecoveryAttemptAtUtc", "ObservedHash", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "RecoveredAtUtc", "RecoveryAttemptCount", "Scope", "Status", "SupersedingRevision", "UserId")
SELECT "Id", "AffectedComponent", "BlocksGarbageCollection", "BlocksLifecycle", "BlocksLogin", "BlocksMerge", "BlocksPublishing", "ConflictingHash", "DiagnosticCode", "ExpectedHash", "FirstDetectedAtUtc", "KeyEpoch", "Kind", "LastDetectedAtUtc", "LastRecoveryAttemptAtUtc", "MembershipEpoch", "NextRecoveryAttemptAtUtc", "ObservedHash", "OriginDeviceId", "OriginInstanceId", "OriginRevision", "RecoveredAtUtc", "RecoveryAttemptCount", "Scope", "Status", "SupersedingRevision", "UserId"
FROM "UserSyncFaults_Format12";
