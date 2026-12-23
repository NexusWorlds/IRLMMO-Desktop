# Windows downloads and Release Manager

Double-click **Build-Website.cmd** once. The **IRLMMO build complete** message lists all three paths after the checks pass. Nothing is installed, uploaded or published to the live server.

| Folder | Package | Destination |
| --- | --- | --- |
| MSI | IRLMMO-Setup-…-x64.msi | Website installer |
| StandAlone | IRLMMO-Desktop-….zip | Website portable download |
| ReleaseManager | IRLMMO-ServerFeed-….zip | Private transfer to the server PC |

Only upload the MSI and standalone ZIP to the website. Copy the **ServerFeed** ZIP to the server PC, extract it and select its **Feed** folder in Release Manager. Validate it there before publishing. The signed minimum stays at 0.0.86. The build uses the existing Windows release key and checks the transfer in a temporary local Release Manager. This is separate from the optional publisher certificate.

The SHA256 file covers all three packages. The first build also keeps the usual release tree under `artifacts/Windows-<version>`. A repeat uses matching timestamped subfolders and leaves the original files intact. Increase the client version for changed releases. Existing release signing, private method map and content baseline checks still apply. The MSI rejects an installed version equal to or newer than itself.

If the command fails, the console stays open and build.log contains the build transcript. Set IRLMMO_NONINTERACTIVE=1 to skip the popup and pause in automation. The CMD passes -IncludeFeed and -ShowCompletion to Build-Website.ps1. Direct PowerShell runs without -IncludeFeed still build only the two website downloads.

Starting with 0.0.138, double-clicking a new MSI shows progress and a **Finish** button after successful setup. Select IRLMMO in the Windows Start menu to play. A cancelled or failed installation has its own message. Uninstall has a separate success message. Silent installations stay silent. Rebuilding the downloads does not modify earlier installers.

Extract the entire portable ZIP before launching IRLMMO.Desktop.exe. Keep the runtime directory with the client. The MSI adds a Start menu shortcut and installs under the player's LocalAppData Programs folder.

## Build machine

Use PowerShell 7.2 or newer, Node, the project's .NET SDK, the x64 .NET Desktop runtime matching the project's target, and Windows Installer and cabinet tools. The command checks PATH, the standard PowerShell 7 location and the installed Codex desktop runtime. Build from the Desktop checkout with its synced Client content. Refresh via Sync-Content.ps1 after source asset or editor changes. Check the normal Build-Desktop.ps1 -Test results before publishing. The website command runs pack and protected method checks, compares every installed payload file with the client, checks MSI metadata and the Start menu target, and starts the extracted client in offline verification mode. It verifies that the runtime resolves inside the extracted folder. Keep the build machine's runtime patched and refresh downloads after updates.

## Publisher identity

Builds are unsigned unless the build environment has IRLMMO_SIGN_THUMBPRINT and IRLMMO_TIMESTAMP_URL set. Use the thumbprint of your trusted code-signing certificate in the CurrentUser or LocalMachine Personal certificate store and the timestamp service supplied by your provider. The publisher must control its private key. Never put certificate secrets in this checkout. Set IRLMMO_REQUIRE_SIGNED to 1 to fail closed without a certificate. With signing enabled, the script checks the signature, signer and timestamp for the client DLL, EXE and final MSI. The existing game update signing key is separate.

If a build fails, review the first failure in build.log. An unknown-publisher warning and a named Defender detection require different investigations. Preserve the exact dialog, downloaded file hash and detection name for review. Keep Windows protections enabled.
