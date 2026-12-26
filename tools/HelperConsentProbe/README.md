# Helper Consent Probe

This lab-only WinForms tool records process-token identity, the interactive session SID, UAC launch results, Windows Hello availability and the actual desktop consent result. The two-factor transaction uses the existing Helper authorization and journal core with a single simulated setting. It has no Windows policy backend.

Build from the repository root.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false' # Only if the local SDK has the documented manifest error
dotnet build tools/HelperConsentProbe/HelperConsentProbe.csproj -c Release
```

Deploy the complete build output, including native SQLite runtime dependencies, to a fresh administrator-controlled directory inside the Windows lab. For the two-factor probe, provision a lab-only PBKDF2-SHA256 verifier as `lab-password.verifier` in that directory (16-byte salt and 32-byte hash as Base64, separated by a colon, 100,000 iterations). Keep the verifier, binaries and journal unwritable to standard accounts.

Launch normally to observe the filtered token, then use **Request UAC**. Exercise both same-account and alternate-account elevation from the relevant interactive sessions. The transaction checks process and session SIDs before collecting factors; that comparison is an observation for this lab and must be supplemented by trusted IPC caller identity in a production Helper. The raw **Check Windows Hello** button records API results without granting authorization. **Test two factors (simulated policy)** prompts for the lab password after Hello, executes at most one simulated write and attempts a replay using the original nonce.

Elevated JSONL evidence and the SQLite journal are written beside the probe. Normal-token JSONL is written to the logon account's LocalAppData. Use [the H01–H06 lab sheet](../../docs/Helper-Explorer-Lab.md) for acceptance criteria and report simulated and Windows evidence separately.
