# Lance les cinq parts des sondes en meme temps (appele par verifier.bat, apres godot-path.bat).
# Sans emplacement de sauvegarde, le jeu n'ecrit rien : les parts ne se genent pas.
$folder = Join-Path ([IO.Path]::GetTempPath()) 'isekai-sondes'
New-Item -ItemType Directory -Force $folder | Out-Null
$runs = foreach ($part in 1..5) {
    $log = Join-Path $folder "sonde$part.log"
    $run = Start-Process -FilePath $env:GODOT_CONSOLE -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err" `
        -ArgumentList '--headless', '--audio-driver', 'Dummy', '--path', "`"$($env:PROJECT_DIR)`"", '--', '--start=Exploration', '--offline', "--probe=$part"
    # Sans lire Handle ici, PowerShell 5.1 perd le code de sortie.
    $null = $run.Handle
    [pscustomobject]@{ Part = $part; Run = $run; Log = $log }
}

$failed = $false
foreach ($r in $runs) {
    if (-not $r.Run.WaitForExit(600000)) {
        Write-Output "Part $($r.Part) : toujours pas finie apres dix minutes, arretee."
        $r.Run.Kill()
        $failed = $true
    }
    elseif ($r.Run.ExitCode -ne 0) {
        $failed = $true
    }

    $lines = @(Get-Content -Encoding UTF8 $r.Log, "$($r.Log).err")
    $lines | Where-Object { $_ -match '\[Sonde\]|^ERROR|^SCRIPT ERROR' } | ForEach-Object { "Part $($r.Part) : $_" }
    if (-not ($lines -match 'tous bons')) { $failed = $true }
}

if ($failed) { Write-Output "Journaux complets : $folder"; exit 1 }
exit 0
