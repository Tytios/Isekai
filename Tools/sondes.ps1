# Lance les huit parts des sondes, et la partie a deux, en meme temps (appele par verifier.bat, apres godot-path.bat).
# Sans emplacement de sauvegarde, le jeu n'ecrit rien : les parts ne se genent pas.
$folder = Join-Path ([IO.Path]::GetTempPath()) 'isekai-sondes'
New-Item -ItemType Directory -Force $folder | Out-Null
$parts = @(1..8 | ForEach-Object { @{ Name = "$_"; Args = @('--offline', "--probe=$_") } })
# La partie a deux : deux jeux qui se parlent, par de faux amis (sans Steam). L'un invite en pleine partie, l'autre arrive.
$parts += @{ Name = 'hote'; Args = @('--offline', '--demo-friends', '--probe=duo') }
$parts += @{ Name = 'ami'; Args = @('--offline', '--demo-friends', '--visit=demo1', '--probe=duo') }
$runs = foreach ($entry in $parts) {
    $part = $entry.Name
    $log = Join-Path $folder "sonde$part.log"
    if ($part -eq 'ami') {
        # L'ami ne frappe qu'une fois la porte ouverte : sur un ordinateur charge, le monde d'en face met du temps a venir.
        $door = Join-Path $folder 'sondehote.log'
        for ($wait = 0; $wait -lt 120 -and -not (Select-String -Path $door -Pattern 'Porte : ' -Quiet); $wait++) { Start-Sleep -Milliseconds 500 }
    }

    $run = Start-Process -FilePath $env:GODOT_CONSOLE -NoNewWindow -PassThru -RedirectStandardOutput $log -RedirectStandardError "$log.err" `
        -ArgumentList (@('--headless', '--audio-driver', 'Dummy', '--path', "`"$($env:PROJECT_DIR)`"") + @('--', '--start=Exploration') + $entry.Args)
    # Sans lire Handle ici, PowerShell 5.1 perd le code de sortie.
    $null = $run.Handle
    [pscustomobject]@{ Part = $part; Run = $run; Log = $log }
}

$failed = $false
foreach ($r in $runs) {
    if (-not $r.Run.WaitForExit(600000)) {
        Write-Output "Part $($r.Part) : toujours pas finie apres dix minutes, arretee."
        # Avec ses enfants : le jeu lui-meme est lance par l'exe console.
        & taskkill.exe /PID $r.Run.Id /T /F | Out-Null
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
