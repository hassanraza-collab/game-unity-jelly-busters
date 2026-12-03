param([string]$src, [string]$out, [int]$x, [int]$y, [int]$w, [int]$h)
# Cuts a widget out of a real-game capture: flood-fills from the crop border over background-blue pixels
# (blue clearly dominant and bright) and makes them transparent; one-pixel fringe is softened.
Add-Type -AssemblyName System.Drawing
$b = [System.Drawing.Bitmap]::new($src)
$c = $b.Clone([System.Drawing.Rectangle]::new($x, $y, $w, $h), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$b.Dispose()
$isBg = { param($p) ($p.B -gt 150) -and ($p.B -lt 247) -and ($p.B -gt $p.R + 60) -and ($p.G -gt 60) }
$seen = New-Object 'bool[,]' $w, $h
$q = New-Object System.Collections.Generic.Queue[int]
for ($i = 0; $i -lt $w; $i++) { $q.Enqueue($i); $q.Enqueue(($h - 1) * $w + $i) }
for ($j = 0; $j -lt $h; $j++) { $q.Enqueue($j * $w); $q.Enqueue($j * $w + $w - 1) }
while ($q.Count -gt 0) {
  $k = $q.Dequeue(); $px = $k % $w; $py = [math]::Floor($k / $w)
  if ($seen[$px, $py]) { continue }
  $p = $c.GetPixel($px, $py)
  if (-not (& $isBg $p)) { continue }
  $seen[$px, $py] = $true
  $c.SetPixel($px, $py, [System.Drawing.Color]::FromArgb(0, 0, 0, 0))
  if ($px -gt 0) { $q.Enqueue($k - 1) }; if ($px -lt $w - 1) { $q.Enqueue($k + 1) }
  if ($py -gt 0) { $q.Enqueue($k - $w) }; if ($py -lt $h - 1) { $q.Enqueue($k + $w) }
}
# soften: opaque pixels touching the removed area get half alpha
for ($py = 1; $py -lt $h - 1; $py++) { for ($px = 1; $px -lt $w - 1; $px++) {
  if ($seen[$px, $py]) { continue }
  if ($seen[($px - 1), $py] -or $seen[($px + 1), $py] -or $seen[$px, ($py - 1)] -or $seen[$px, ($py + 1)]) {
    $p = $c.GetPixel($px, $py); $c.SetPixel($px, $py, [System.Drawing.Color]::FromArgb(150, $p.R, $p.G, $p.B)) }
} }
$c.Save($out, [System.Drawing.Imaging.ImageFormat]::Png); $c.Dispose()
