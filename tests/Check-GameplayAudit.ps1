# Invoked by Verify-Reliability with its isolated game pair and Probe helper.
$catalog = @{}
foreach ($section in 'items', 'objects', 'recipes', 'fishing') {
    $command = "gameplay-catalog|$section"
    $copies = foreach ($peer in 0,1) {
        $reply = Probe $peer $command
        $reply.Substring($command.Length + 1).TrimEnd()
    }
    $catalog[$section] = @($copies[0] | ConvertFrom-Csv -Delimiter "`t")
    Check ($catalog[$section].Count -gt 0) "The installed game exports $($catalog[$section].Count) $section rows"
    if ($section -ne 'objects') {
        Check ($copies[0] -ceq $copies[1]) "Both games load the same $section definitions"
    }
    foreach ($peer in 0,1) {
        $path = Join-Path $evidence "gameplay-$section-peer$peer.tsv"
        [IO.File]::WriteAllText($path, $copies[$peer] + [Environment]::NewLine)
    }
}

function Audit-Entry([string]$category, [string]$id, [string]$context, [string]$nativePath) {
    [pscustomobject][ordered]@{
        Category = $category
        Id = $id
        Context = $context
        NativePath = $nativePath
        Status = 'Pending'
        Evidence = ''
        Notes = ''
    }
}

$specialInteractions = @(
    'Alchemy', 'Autopsy', 'Barricade', 'Builder', 'CargoLift', 'Chest', 'ChoirPlace', 'ConveyorCell',
    'ConveyorTransporterStation', 'Craft', 'Crematorium', 'Embalm', 'FightBuilder', 'FighterContainer',
    'FlagStand', 'Garden', 'GardenStation', 'Grave', 'PanicReductionMachine', 'PorterStation', 'PowerSource',
    'PrayerStand', 'ResurrectionTable', 'RiverDump', 'Station', 'TakeAll', 'TownBuildingPlace',
    'TownPalette', 'WellUpgrade', 'Zombie', 'ZombieCarrier', 'ZombieClay', 'ZombieMine', 'ZombieSand', 'ZombieSawmill'
)
$checklist = @(
    foreach ($item in $catalog.items | Where-Object id -ne 'empty') {
        Audit-Entry 'Item pickup' $item.id $item.size $item.type
        if ($item.equippable -eq 'True') { Audit-Entry 'Equipment' $item.id $item.quality $item.type }
        if ($item.seed -eq 'True' -or $item.fertilizer -eq 'True') {
            $path = if ($item.seed -eq 'True') { 'Seed' } else { 'Fertilizer' }
            Audit-Entry 'Garden item' $item.id '' $path
        }
    }
    foreach ($object in $catalog.objects) {
        if ([int]$object.hp -gt 0 -and [int]$object.workPerHit -gt 0 -and $object.infiniteHp -eq 'False' -and
            ($object.deathDrops -eq 'True' -or $object.refills -eq 'True' -or $object.tool -ne 'None')) {
            Audit-Entry 'Harvest object' $object.id $object.placedIn "$($object.tool) / $($object.interaction)"
        }
        if ($object.interaction -in $specialInteractions) {
            Audit-Entry 'Station or interaction' $object.id $object.placedIn $object.interaction
        }
    }
    foreach ($recipe in $catalog.recipes) {
        $path = if ($recipe.autopsy -eq 'True') { 'Autopsy' }
            elseif ($recipe.instant -eq 'True') { 'Instant' }
            elseif ($recipe.auto -eq 'True') { 'Timed' }
            else { $recipe.type }
        Audit-Entry 'Recipe' $recipe.id $recipe.station $path
    }
    foreach ($fish in $catalog.fishing) {
        Audit-Entry 'Fishing' $fish.id $fish.reservoir $fish.fish
    }
)
$checklistPath = Join-Path $evidence 'gameplay-checklist.tsv'
$checklist | Export-Csv -LiteralPath $checklistPath -Delimiter "`t" -NoTypeInformation -Encoding UTF8
$checklist | Group-Object Category | Sort-Object Name | ForEach-Object {
    Write-Output "$($_.Name) $($_.Count) candidates"
}
