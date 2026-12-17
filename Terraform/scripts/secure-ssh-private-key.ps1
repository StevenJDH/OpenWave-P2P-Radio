# Restrict an OpenWave-generated PEM to the Windows account running Terraform.
# Run only on Windows. This script changes NTFS ACLs, not the PEM contents.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$KeyPath
)

$ErrorActionPreference = 'Stop'

if (-not [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform(
        [System.Runtime.InteropServices.OSPlatform]::Windows)) {
    throw 'This SSH key ACL helper must run on Windows.'
}

if (-not [System.IO.File]::Exists($KeyPath)) {
    throw "SSH private key does not exist: $KeyPath"
}

$currentSid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User
if ($null -eq $currentSid) {
    throw 'Could not identify the current Windows account SID.'
}

# Work with SIDs rather than localized names. This also removes orphaned
# UNKNOWN\UNKNOWN entries that cannot reliably be removed by account name.
$security = [System.IO.File]::GetAccessControl($KeyPath)
$security.SetAccessRuleProtection($true, $false) # Disable and remove inherited ACEs.

$existingRules = @($security.GetAccessRules(
    $true, $false, [System.Security.Principal.SecurityIdentifier]))
foreach ($rule in $existingRules) {
    [void]$security.RemoveAccessRuleSpecific($rule)
}

$owner = $security.GetOwner([System.Security.Principal.SecurityIdentifier])
if ($owner.Value -ne $currentSid.Value) {
    $security.SetOwner($currentSid)
}

# Only the current user needs access; FullControl also lets Terraform rewrite
# its own key if the resource changes. Never grant Everyone or Users.
$userRule = [System.Security.AccessControl.FileSystemAccessRule]::new(
    $currentSid,
    [System.Security.AccessControl.FileSystemRights]::FullControl,
    [System.Security.AccessControl.AccessControlType]::Allow)
$security.AddAccessRule($userRule)
[System.IO.File]::SetAccessControl($KeyPath, $security)

# Fail Terraform's apply if the resulting ACL still exposes the private key.
$verified = [System.IO.File]::GetAccessControl($KeyPath)
$rules = @($verified.GetAccessRules(
    $true, $true, [System.Security.Principal.SecurityIdentifier]))
$verifiedOwner = $verified.GetOwner([System.Security.Principal.SecurityIdentifier])
if (-not $verified.AreAccessRulesProtected -or
    $verifiedOwner.Value -ne $currentSid.Value -or
    $rules.Count -ne 1 -or
    $rules[0].IdentityReference.Value -ne $currentSid.Value -or
    $rules[0].AccessControlType -ne [System.Security.AccessControl.AccessControlType]::Allow) {
    throw 'SSH private key ACL verification failed: the key may be accessible to another account.'
}

Write-Host "Restricted SSH private key access to the current Windows account ($($currentSid.Value))."
