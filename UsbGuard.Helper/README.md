# USB Guard Helper

This first Windows backend supports an exact, administrator-approved, present USBSTOR storage disk on a standalone Windows workgroup client. Use the [Helper acceptance checklist](../docs/Helper-Explorer-Lab.md) to evaluate additional configurations. The portable application stays in the ordinary user context and opens the installed Helper from the **Chính sách Windows…** button in **Quản lý USB**.

## Install on a lab client

Build and publish the Helper independently of the portable application.

```powershell
dotnet publish UsbGuard.Helper/UsbGuard.Helper.csproj -c Release -r win-x64 --self-contained false -o helper-publish
Compress-Archive -Path helper-publish/* -DestinationPath helper.zip
Get-FileHash helper.zip -Algorithm SHA256
```

The lab client requires the .NET 8 Desktop Runtime. In an elevated PowerShell session, locate and review the exact storage disk instance IDs, then install the approved ZIP by hash.

```powershell
Get-CimInstance Win32_DiskDrive | Select-Object Model, PNPDeviceID, InterfaceType
& .\tools\Install-Helper.ps1 -PackagePath .\helper.zip -ExpectedSha256 '<approved SHA-256>' -Targets @('<approved exact USBSTOR instance ID>')
```

Choose the separate Helper application password when prompted. The installer creates the baseline, password verifier and protected Data directory inside Program Files. Existing installations require an administrator-reviewed upgrade that preserves their transaction journal and baseline. Use a strong unique password for deployment.

## Apply, verify and rollback

1. Start USB Guard as an ordinary process. Open the Helper from the USB management tab and authorize UAC.
2. Select an approved USB storage disk. Close any open files on that USB before applying the policy. Confirm the device removal warning, Windows Hello and the Helper password.
3. Helper applies the exact deny-list policy and requests removal of the selected disk's devnode using PnPUtil without force. Safely reattach the USB and choose **Xác minh giao dịch** to observe the effective policy receipt and PnP state separately.
4. Select the recorded transaction and choose **Hoàn tác giao dịch**. Reattach the device to verify restoration. If its previously blocked devnode still reports error 1 or 28, repeat the same rollback to refresh that devnode. A previously completed rollback preserves the policy receipt.

The transaction journal and private audit file are in `C:\Program Files\UsbGuard Helper\Data`. The Helper uses the actual named-pipe server process identity and interactive session SID. Cross-account UAC is refused. The Windows Security PIN dialog is requested with the Helper HWND; on affected Windows builds, the foreground assist only raises a newly observed CredentialUIBroker window during that consent operation.

## Scope and independent recovery

The backend updates the three effective Registry policy values for an otherwise unconfigured exact device-instance deny list. It does not persist a Local GPO Registry.pol file. Existing configured deny lists are refused. Only one exact target can be owned by the backend at a time. Policy refresh and managed environments require their own validation. Domain, Entra ID and MDM-managed machines are refused.

Successful policy writes use a Windows Registry transaction and receipt seal. A failed or interrupted seal, a change of observed revision, or an external conflicting setting requires independent recovery. Identical writes can be optimized away by Windows and cannot be proven as separate changes through key timestamps. See the [lab evidence](../docs/handoffs/helper-windows-lab1.md) before using this backend on managed endpoints.

For an isolated lab recovery, consult the protected journal and compare the three values with the recorded pre-state and target. An administrator can export the current registry key first, then restore only the three confirmed test-owned values to their recorded states through the independent Windows policy management path. For the tested initially absent baseline, this means reviewing and removing only `DenyInstanceIDs`, `DenyInstanceIDsRetroactive` and the single list value `1` at:

```
HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions
HKLM\SOFTWARE\Policies\Microsoft\Windows\DeviceInstall\Restrictions\DenyInstanceIDs
```

Preserve unrelated values and entries. If there is a conflict, the responsible administrator determines the correct external policy before making changes. Verify the resulting effective configuration, PnP status and read access after reattachment. Retain the journal and evidence of the independent recovery.
