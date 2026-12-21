param([string]$Output='out')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
if(Test-Path -LiteralPath $Output){throw 'Output exists, choose a new name'}
$dir=(New-Item -ItemType Directory -Path $Output).FullName
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$speech=(Get-ChildItem -Path "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Speech\*\System.Speech.dll" | Select-Object -First 1).FullName
$src=@(Get-ChildItem -LiteralPath .\src -Filter *.cs | ForEach-Object {$_.FullName})
if(Test-Path -LiteralPath .\Documents.cs){$src+=(Resolve-Path .\Documents.cs).Path}
$common=@('/nologo','/win32icon:assets\M.ico','/resource:assets\M-96.png,Meeting.png','/platform:x64','/codepage:65001','/optimize+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Xml.dll','/r:System.Management.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:System.Xaml.dll","/resource:src\Desk.xaml,Desk.xaml","/resource:src\Web.html,Web.html","/r:$speech")
foreach($target in @('exe','winexe')){
 $file=if($target -eq 'exe'){'meeting.exe'}else{'MeetingDesk.exe'}
 & "$fx\csc.exe" @common "/target:$target" "/out:$dir\$file" @src
 if($LASTEXITCODE){throw 'Compilation failed'}
}
Get-ChildItem -LiteralPath $dir | Select-Object Name,Length