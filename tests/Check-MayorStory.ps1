function Wait-MayorStory([int]$seconds, [scriptblock]$condition) {
    $deadline = (Get-Date).AddSeconds($seconds)
    do {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)
    return $false
}

function MayorQuestOnBoth([string]$quest, [string]$state) {
    $query = "story-quests|^$([regex]::Escape($quest))$"
    (Probe 0 $query) -match "=$state\s*$" -and (Probe 1 $query) -match "=$state\s*$"
}

function Watch-MayorStory([int]$peer, [string]$script) {
    Check (Wait-MayorStory 18 {
        $scene = Probe $peer scene-share
        if ($scene -match "watching=.*:${script}:") { return $true }
        if ($scene -match "offer from .*\(${script}\)") {
            Probe $peer 'scene-answer|watch' | Out-Null
        }
        return $false
    }) "Player $peer watches $script"
}

function Click-MayorAnswer([int]$peer, [string]$answer) {
    $line = [regex]::Match((Probe $peer answers), '(?m)^ANSWERS (.+)').Groups[1].Value.Trim()
    $index = [Array]::IndexOf(($line -split ' ; '), $answer)
    $index -ge 0 -and (Probe $peer "answer-click|$index") -match "(?m)^ANSWER-CLICK $([regex]::Escape($answer))$"
}

function Advance-MayorStory([int]$owner) {
    Probe $owner story-advance | Out-Null
    Probe (1-$owner) story-advance | Out-Null
}

function Choose-MayorAnswer([int]$owner, [string]$answer) {
    Check (Wait-MayorStory 55 {
        if (Click-MayorAnswer $owner $answer) { return $true }
        Advance-MayorStory $owner
        return $false
    }) "Player $owner chooses $answer through the native UI"
}

function Complete-MayorStory([int]$owner, [string]$quest) {
    $viewer = 1-$owner
    # Pause the viewer briefly so the owner can finish the conversation first.
    $advanceViewerAfter = (Get-Date).AddSeconds($(if ($quest -eq '37_village_forest_pass') { 6 } else { 0 }))
    Check (Wait-MayorStory 105 {
        Click-MayorAnswer $owner common_leave | Out-Null
        if ((MayorQuestOnBoth $quest Completed) -and
            (Probe $owner sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
            (Probe $viewer sleep-state) -match 'control=True.*flow=True.*teleport=True' -and
            (Probe $viewer scene-share) -match 'watching=hidden') { return $true }
        Probe $owner story-advance | Out-Null
        if ((Get-Date) -ge $advanceViewerAfter) { Probe $viewer story-advance | Out-Null }
        return $false
    }) "Both players complete $quest and regain control"
}

Probe 0 'quest-start|37_village_forest_pass' | Out-Null
Check (Wait-MayorStory 10 { MayorQuestOnBoth '37_village_forest_pass' InProgress }) 'Both copies have the forest pass request'
Probe 0 'body-to|-95.22|-102.20|0' | Out-Null
Probe 0 'party-talk|npc_head_of_the_village' | Out-Null
Watch-MayorStory 1 'npc_head_of_the_village'
Choose-MayorAnswer 0 '37_village_forest_pass_1'
Choose-MayorAnswer 0 '37_village_forest_pass_5'
Complete-MayorStory 0 '37_village_forest_pass'
Check ((Probe 1 answers) -match '(?m)^ANSWERS none\s*$') 'The guest has no leftover mayor choice'
Check (Select-String -LiteralPath (Join-Path $paths[1] 'BepInEx\LogOutput.log') -SimpleMatch -Quiet -Pattern 'Scene share: following the answer "37_village_forest_pass_5"') 'The guest follows the host choice in the nested mayor dialogue'
foreach ($peer in 0,1) {
    Check (Select-String -LiteralPath (Join-Path $paths[$peer] 'GK2Coop-Artifacts\Player-test.log') -Quiet -Pattern '#talk#.*37_village_forest_pass_29\s*$') "Player $peer sees the final line of the mayor follow-up"
}

Probe 1 'body-to|67.88|-17.32|1.20' | Out-Null
Start-Sleep -Milliseconds 750
Probe 1 'party-talk|royal_mailbox' | Out-Null
Watch-MayorStory 0 royal_mailbox
foreach ($answer in '38_village_mailbox_1','38_village_mailbox_repair_full','38_village_mailbox_verification',
    '38_village_mailbox_verification_1_a','38_village_mailbox_certificate') {
    Choose-MayorAnswer 1 $answer
}
Complete-MayorStory 1 '38_village_mailbox_certificate'
Check (MayorQuestOnBoth '52_village_pass_papers' InProgress) 'The mailbox unlocks the paperwork delivery for both'
$issued = @(foreach ($peer in 0,1) {
    Select-String -LiteralPath (Join-Path $paths[$peer] 'GK2Coop-Artifacts\Player-test.log') -Pattern '^DropItem: temp_village_head_paper 1\s*$'
})
Check ($issued.Count -eq 1) 'The certificate is issued once across both game copies'
