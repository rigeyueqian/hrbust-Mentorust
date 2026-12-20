$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$out=Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
$env:CARGO_TARGET_DIR=Join-Path $PSScriptRoot 'target'
$env:LIBPCAP_LIBDIR=Join-Path $env:CARGO_TARGET_DIR 'npcap'
New-Item -ItemType Directory -Force $env:LIBPCAP_LIBDIR | Out-Null
Copy-Item "$env:windir\System32\wpcap.dll","$env:windir\System32\Packet.dll" $env:LIBPCAP_LIBDIR -Force
$env:LIBPCAP_VER='1.9.1'
$env:CARGO_PROFILE_RELEASE_LTO='false'
$env:CARGO_PROFILE_RELEASE_CODEGEN_UNITS='16'
$env:CARGO_PROFILE_RELEASE_STRIP='true'
$env:CARGO_ENCODED_RUSTFLAGS="--remap-path-prefix=$PSScriptRoot=/build"+[char]31+"--remap-path-prefix=$env:USERPROFILE=/user"
cargo build --locked --release --target x86_64-pc-windows-gnu
if($LASTEXITCODE){throw 'Rust build failed'}
Copy-Item 'target\x86_64-pc-windows-gnu\release\mentorust.exe' "$out\Mentorust.exe" -Force
$ErrorActionPreference='Stop'
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
foreach($pair in @{'Session'='MentorustSession';'Login'='校园网登录';'Silent'='MentorustSilent'}.GetEnumerator()){
    $extra = @()
    if($pair.Key -ne "Session") { $extra = @("WiredAuth.cs") }
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$out\$($pair.Value).exe" "$($pair.Key).cs" @extra
    if($LASTEXITCODE){throw "Compile failed: $($pair.Key)"}
}
Copy-Item *.cmd,README.md,LICENSE,pcap\LICENSE-MIT,pcap\LICENSE-APACHE $out -Force
