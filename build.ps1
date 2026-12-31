param([string]$Game = "C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$managed = "$Game\NuclearOption_Data\Managed"

& $csc /nologo /out:Tests.exe Guidance.cs Circuit.cs Relief.cs Join.cs Handling.cs Tests.cs
if ($LASTEXITCODE) { throw "test build failed" }
& .\Tests.exe
if ($LASTEXITCODE) { throw "tests failed" }

# The mod reaches some private game fields by name, which the compiler cannot check.
Add-Type -Path "$Game\BepInEx\core\Mono.Cecil.dll"
$module = [Mono.Cecil.ModuleDefinition]::ReadModule("$managed\Assembly-CSharp.dll")
$source = (Get-Content LandingHud.cs, Airframe.cs, Legs.cs, NativePanel.cs) -join "`n"
foreach ($m in [regex]::Matches($source, 'Find\(typeof\((\w+)\), "(\w+)"\)')) {
    $type = $module.Types | Where-Object { $_.Name -eq $m.Groups[1].Value }
    $field = $type.Fields | Where-Object { $_.Name -eq $m.Groups[2].Value }
    if (-not $field) { throw "game field missing: $($m.Value)" }
    Write-Output "ok $($type.Name).$($field.Name) : $($field.FieldType.Name)"
}

$refs = @("$Game\BepInEx\core\BepInEx.dll", "$Game\BepInEx\core\0Harmony.dll")
foreach ($n in "mscorlib", "netstandard", "System", "System.Core", "Assembly-CSharp", "Mirage", "UnityEngine", "UnityEngine.CoreModule", "UnityEngine.IMGUIModule", "UnityEngine.InputLegacyModule", "UnityEngine.TextRenderingModule", "UnityEngine.PhysicsModule", "UnityEngine.AudioModule", "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.UIElementsModule", "Unity.TextMeshPro") {
    $refs += "$managed\$n.dll"
}
& $csc /nologo /target:library /nostdlib /noconfig /out:ShortFinal.dll ($refs | ForEach-Object { "/r:$_" }) Guidance.cs Circuit.cs Relief.cs Join.cs Handling.cs Ground.cs Airframe.cs Legs.cs Plugin.cs LandingHud.cs MapMark.cs MapPick.cs MapLink.cs TacticalLink.cs AutolandLink.cs PadLink.cs TacticalPage.cs SideView.cs NativePanel.cs
if ($LASTEXITCODE) { throw "mod build failed" }
Write-Output "built ShortFinal.dll"
