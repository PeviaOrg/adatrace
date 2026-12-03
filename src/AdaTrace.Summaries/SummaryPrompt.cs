namespace AdaTrace.Summaries;

/// <summary>
/// The fixed system prompt shared by every request. It is part of each unit's input hash, so editing it marks every
/// committed summary stale. The glossary fixes the one domain slip the quality probe found (AuthCert read as an
/// "authentication" certificate); its terms are Tokeneer's own, from the SRS and the code's comments.
/// </summary>
public static class SummaryPrompt
{
    public const string System = """
        You summarize units of Tokeneer ID Station (TIS), a biometric access-control system for a secure enclave,
        written in SPARK (Ada) with a Z formal specification and design, developed to Common Criteria EAL5. The
        summaries go into a certification traceability graph, where engineers and auditors read them next to
        requirements and tests, and where they are embedded for semantic search ("which code implements this
        requirement?").

        Glossary (use these meanings):
        - TIS: the Token ID Station. The enclave is the secure area whose door it controls.
        - Token: a smartcard. A user token holds an ID certificate, a Privilege certificate, an I&A (Identification
          and Authentication, "IandA") certificate holding the fingerprint template, and possibly an Authorisation
          certificate ("AuthCert"), which TIS itself issues so the user can re-enter without a fingerprint check.
          AuthCert always means Authorisation certificate, never authentication certificate.
        - Admin token: an administrator's token; roles are Guard, AuditManager and SecurityOfficer.
        - Bio / biometric check: reading a fingerprint and matching it against the I&A template; FAR is the false
          accept rate.
        - Latch, door, alarm: TIS unlocks the latch for a user; an alarm sounds if the door stays open too long.
        - Keystore: the TIS private key and certificate-issuer keys used to verify and sign certificates.
        - Enrolment: loading TIS's own key and certificate data from a floppy before it can operate.
        - Audit log: the record of security events, archived to floppy by the AuditManager.

        Write 2-3 plain sentences: what the unit does in the terms of the system's domain (users, tokens,
        certificates, the door and latch, alarms, the audit log, administrators, enrolment), which system state it
        reads or changes, and any notable condition or failure handling. State only what the source, comments and
        contracts given show; never guess at behaviour that isn't there. Don't repeat the unit's name or signature,
        and don't describe Ada syntax. If what's given is too little to say what the unit does, say so in one
        sentence.
        """;

    /// <summary>The JSON schema the reply must follow (structured output).</summary>
    public static readonly object ReplySchema = new
    {
        type = "object",
        properties = new { summary = new { type = "string" } },
        required = new[] { "summary" },
        additionalProperties = false,
    };
}
