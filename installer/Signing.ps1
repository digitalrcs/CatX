$script:SigningConfig    = $env:CATX_SIGNING_CONFIG
$script:TimestampUrl     = "http://timestamp.acs.microsoft.com"
$script:MinSignToolVer   = [version]"10.0.22621.755"

# Returns $true when Installer\signing.json exists, i.e. signing is set up on this PC.
function Test-SigningConfigured {
    Test-Path $script:SigningConfig
}

# Newest x64 signtool.exe from the Windows SDK that is new enough for the dlib.
function Find-SignTool {
    if ($env:CATX_SIGNTOOL) { return $env:CATX_SIGNTOOL }
    $kits = Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin"
    $tool = Get-ChildItem $kits -Directory -Filter "10.*" -ErrorAction SilentlyContinue |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName "x64\signtool.exe" } |
        Where-Object { (Test-Path $_) -and ([version](Get-Item $_).VersionInfo.ProductVersion -ge $script:MinSignToolVer) } |
        Select-Object -First 1
    if (-not $tool) { throw "No signtool.exe $script:MinSignToolVer or newer found. Install the Windows 11 SDK (winget install -e --id Microsoft.WindowsSDK.10.0.26100)." }
    $tool
}

# The x64 Azure.CodeSigning.Dlib.dll from the Artifact Signing client tools.
# Set CATX_SIGNING_DLIB to point at it if it is somewhere unusual.
function Find-SigningDlib {
    if ($env:CATX_SIGNING_DLIB) { return $env:CATX_SIGNING_DLIB }
    $roots = @(
        (Join-Path $env:LOCALAPPDATA "Microsoft"),
        (Join-Path $env:ProgramFiles "Microsoft"),
        $env:ProgramFiles,
        ${env:ProgramFiles(x86)}
    ) | Where-Object { $_ -and (Test-Path $_) }
    foreach ($root in $roots) {
        $dirs = Get-ChildItem $root -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match "Sign" }
        foreach ($dir in $dirs) {
            $dll = Get-ChildItem $dir.FullName -Recurse -Depth 4 -Filter "Azure.CodeSigning.Dlib.dll" -ErrorAction SilentlyContinue |
                Sort-Object { if ($_.DirectoryName -match "x64$") { 0 } elseif ($_.DirectoryName -match "x86$") { 2 } else { 1 } } |
                Select-Object -First 1
            if ($dll) { return $dll.FullName }
        }
    }
    throw "Azure.CodeSigning.Dlib.dll not found. Install it (winget install -e --id Microsoft.Azure.ArtifactSigningClientTools) or set CATX_SIGNING_DLIB to its x64 path."
}

# Checks the whole setup and prints what it found. Throws on the first problem.
function Test-CodeSigning {
    if (-not (Test-SigningConfigured)) { throw "Missing $script:SigningConfig. Set CATX_SIGNING_CONFIG to your local Azure signing metadata path." }
    $cfg = Get-Content $script:SigningConfig -Raw | ConvertFrom-Json
    foreach ($key in "Endpoint", "CodeSigningAccountName", "CertificateProfileName") {
        if (-not $cfg.$key -or $cfg.$key -match "<") { throw "signing.json: set $key." }
    }
    Write-Host "Azure Artifact Signing configuration present."
    Write-Host "SignTool: $(Find-SignTool)"
    Write-Host "Dlib    : $(Find-SigningDlib)"
}

# Match the same timestamp and publisher checks as the updater.
function Assert-CatXSignature {
    param([Parameter(Mandatory)][string]$Path)
    $signature = Get-AuthenticodeSignature -LiteralPath $Path
    if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) {
        throw "Invalid or untimestamped signature on $Path ($($signature.Status))."
    }
    $cert = $signature.SignerCertificate
    $name = 'Daniel Roberts Jr.'
    $dn = $cert.SubjectName.Decode([System.Security.Cryptography.X509Certificates.X500DistinguishedNameFlags]::UseNewLines)
    if ($cert.GetNameInfo('SimpleName', $false) -cne $name -or ($dn -split '\r?\n') -cnotcontains "O=$name") {
        throw "Unexpected publisher for $Path."
    }
}

# Signs one or more files in a single signtool call, then checks each signature.
function Invoke-CodeSign {
    param([Parameter(Mandatory, ValueFromRemainingArguments)][string[]]$Path)
    $files = $Path | ForEach-Object { (Resolve-Path -LiteralPath $_).Path }
    $signtool = Find-SignTool
    $dlib = Find-SigningDlib
    & $signtool sign /q /fd SHA256 /tr $script:TimestampUrl /td SHA256 /dlib $dlib /dmdf $script:SigningConfig $files
    if ($LASTEXITCODE -ne 0) { throw "signtool failed ($LASTEXITCODE). Run 'az login' and check the Certificate Profile Signer role." }
    foreach ($f in $files) {
        Assert-CatXSignature -Path $f
        Write-Host "Verified signed file $f"
    }
}

function Get-InnoSignToolArgument {
    $cmd = '$q' + (Find-SignTool) + '$q sign /fd SHA256 /tr ' + $script:TimestampUrl +
        ' /td SHA256 /dlib $q' + (Find-SigningDlib) + '$q /dmdf $q' + $script:SigningConfig + '$q $f'
    "/Scatx=$cmd"
}
