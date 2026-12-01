function Wait-AnimationEvidence([int]$seconds, [scriptblock]$test) {
    $deadline = [DateTime]::UtcNow.AddSeconds($seconds)
    do {
        if (& $test) { return $true }
        Start-Sleep -Milliseconds 200
    } while ([DateTime]::UtcNow -lt $deadline)
    return $false
}

function Animation-Owner([int]$peer) {
    [regex]::Match((Probe $peer party-state), '\bid=(\d+)').Groups[1].Value
}

function Join-AnimationViews([string]$actorImage, [string]$viewerImage, [string]$output, [switch]$CloseUp) {
    Add-Type -AssemblyName System.Drawing
    $left = [System.Drawing.Image]::FromFile($actorImage)
    try {
        $right = [System.Drawing.Image]::FromFile($viewerImage)
        try {
            $width = [Math]::Min(960, [Math]::Max($left.Width, $right.Width))
            $height = [int]($width * 9 / 16)
            $bitmap = [System.Drawing.Bitmap]::new($width * 2, $height + 32)
            try {
                $draw = [System.Drawing.Graphics]::FromImage($bitmap)
                $font = [System.Drawing.Font]::new('Segoe UI', 12)
                try {
                    $draw.Clear([System.Drawing.Color]::FromArgb(26, 28, 32))
                    $draw.DrawString('Acting player', $font, [System.Drawing.Brushes]::White, 10, 5)
                    $draw.DrawString('Observer', $font, [System.Drawing.Brushes]::White, $width + 10, 5)
                    $images = $left,$right
                    $scale = if ($CloseUp) { 0.30 } else { 1.0 }
                    $draw.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
                    for ($i = 0; $i -lt $images.Count; $i++) {
                        $source = $images[$i]
                        $cropWidth = [int]($source.Width * $scale)
                        $cropHeight = [int]($source.Height * $scale)
                        $destination = [System.Drawing.Rectangle]::new($i * $width, 32, $width, $height)
                        $draw.DrawImage($source, $destination, [int](($source.Width - $cropWidth) / 2),
                            [int](($source.Height - $cropHeight) / 2), $cropWidth, $cropHeight, [System.Drawing.GraphicsUnit]::Pixel)
                    }
                    $bitmap.Save($output, [System.Drawing.Imaging.ImageFormat]::Png)
                } finally {
                    $font.Dispose()
                    $draw.Dispose()
                }
            } finally { $bitmap.Dispose() }
        } finally { $right.Dispose() }
    } finally { $left.Dispose() }
}

function Start-AnimationEvidence([int]$actor, [int]$viewer, [string]$label, [string]$pose, [int]$duration = 9) {
    $owner = Animation-Owner $actor
    $trace = @{
        ActorCsv = Join-Path $evidence "$label-actor.csv"
        ViewerCsv = Join-Path $evidence "$label-viewer.csv"
        ActorImage = Join-Path $evidence "$label-actor.png"
        ViewerImage = Join-Path $evidence "$label-viewer.png"
        Pair = Join-Path $evidence "$label-pair.png"
        Owner = $owner
        Label = $label
    }
    Probe $viewer "sample-animations|$($trace.ViewerCsv)|$duration|$($trace.ViewerImage)|$owner|$pose" | Out-Null
    Probe $actor "sample-animations|$($trace.ActorCsv)|$duration|$($trace.ActorImage)|$owner|$pose" | Out-Null
    return $trace
}

function Read-AnimationEvidence($trace) {
    Check (Wait-AnimationEvidence 40 { (Test-Path $trace.ActorCsv) -and (Test-Path $trace.ViewerCsv) }) "$($trace.Label) records both animation streams" | Out-Host
    Check (Wait-AnimationEvidence 5 { (Test-Path $trace.ActorImage) -and (Test-Path $trace.ViewerImage) }) "$($trace.Label) captures the active pose on both screens" | Out-Host
    Join-AnimationViews $trace.ActorImage $trace.ViewerImage $trace.Pair
    $trace.ActorRows = @(Import-Csv $trace.ActorCsv | Where-Object owner -eq $trace.Owner)
    $trace.ViewerRows = @(Import-Csv $trace.ViewerCsv | Where-Object owner -eq $trace.Owner)
    return $trace
}
