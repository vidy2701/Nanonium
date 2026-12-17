# Larp Launcher - a launcher for larp v1.3.1 (Community AMD build).
#
# Every option is written at once to the file the game reads:
#   options.ini                  frame rate, stream budget, render scale (bin\launch.ps1 reads it)
#   game-dir.txt                 the game's folder
#   bin\overrides.ini            the LARP_ switches that differ from bin\launch.ps1 (launch.ps1 reads it last)
#   controls.ini                 mouse and keyboard
#   mods\LarpKeys.ini            F5 / F8 helper
#   data\7952987A\settings.ini   the game's own settings (the F10 menu's file)
#   mods\*.asi / *.dll           a mod is turned off by renaming it to *.off
# Its own choices (console, intro, shader check) and the sessions are in launcher.ini and logs\sessions.csv.
# After each run it reads logs\play.log: the session's length and the median frame time while in the world.
param([switch]$SelfTest, [switch]$WriteTest, [string]$Shot, [string]$ShotPage = 'Play')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase, System.Windows.Forms

$Here     = Split-Path -Parent $PSScriptRoot          # bin\launcher -> bin
$Root     = Split-Path -Parent $Here                  # the package folder (Larp)
$LaunchPs = Join-Path $Here 'launch.ps1'
$OverPath = Join-Path $Here 'overrides.ini'
$OptPath  = Join-Path $Root 'options.ini'
$CtlPath  = Join-Path $Root 'controls.ini'
$GameDirTxt = Join-Path $Root 'game-dir.txt'
$KeysPath = Join-Path $Root 'mods\LarpKeys.ini'
$GamePath = Join-Path $Root 'data\7952987A\settings.ini'
$StatePath = Join-Path $Root 'launcher.ini'
$LogDir   = Join-Path $Root 'logs'
$PlayLog  = Join-Path $LogDir 'play.log'
$RunLog   = Join-Path $LogDir 'launcher-run.log'
$Sessions = Join-Path $LogDir 'sessions.csv'
$Build    = 'v1.3.1'
$Inv      = [Globalization.CultureInfo]::InvariantCulture

# ------------------------------------------------------------------------------------------------
# Files
# ------------------------------------------------------------------------------------------------
function Read-Text([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    return [IO.File]::ReadAllText($Path)
}
function Write-Text([string]$Path, [string]$Text) {
    # Kept as the file was: with a byte-order mark only if it had one. Written next to it first,
    # then put in its place, so a failed write never leaves half a file.
    $bom = $false
    if (Test-Path -LiteralPath $Path) {
        $b = [IO.File]::ReadAllBytes($Path)
        $bom = $b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF
    } else {
        $dir = Split-Path -Parent $Path
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
    }
    $tmp = "$Path.launcher-tmp"
    [IO.File]::WriteAllText($tmp, $Text, (New-Object Text.UTF8Encoding($bom)))
    if (Test-Path -LiteralPath $Path) { [IO.File]::Replace($tmp, $Path, [NullString]::Value) } else { [IO.File]::Move($tmp, $Path) }
}
function Get-IniValue([string]$Path, [string]$Key) {
    $t = Read-Text $Path
    if ($null -eq $t) { return $null }
    $m = [regex]::Match($t, '(?im)^[ \t]*' + [regex]::Escape($Key) + '[ \t]*=[ \t]*([^\r\n;#]*)')
    if ($m.Success) { return $m.Groups[1].Value.Trim() }
    return $null
}
function Set-IniValue([string]$Path, [string]$Key, [string]$Value) {
    $t = Read-Text $Path
    if ($null -eq $t) { $t = '' }
    $nl = if ($t -match "`r`n") { "`r`n" } else { "`n" }
    $rx = [regex]('(?im)^([ \t]*' + [regex]::Escape($Key) + '[ \t]*=[ \t]*)([^\r\n;#]*?)([ \t]*([;#][^\r\n]*)?)$')
    if ($rx.IsMatch($t)) {
        $t = $rx.Replace($t, { param($m) $m.Groups[1].Value + $Value + $m.Groups[3].Value }, 1)
    } else {
        if ($t.Length -gt 0 -and -not $t.EndsWith("`n")) { $t += $nl }
        $t += "$Key = $Value$nl"
    }
    Write-Text $Path $t
}

# launch.ps1's switches: the ones it sets (their value) and the ones it names in a comment (unset).
function Read-LaunchSwitches {
    $result = [ordered]@{}
    if (-not (Test-Path -LiteralPath $LaunchPs)) { return $result }
    $prev = ''
    foreach ($line in [IO.File]::ReadAllLines($LaunchPs)) {
        $set = $line -match '^(\$env:|if \()'
        $named = $line -match '^#\s*\$env:LARP_'
        if ($set -or $named) {
            $note = ''
            $inline = [regex]::Match($line, "'\s+#\s*(.+)$")
            if ($inline.Success) { $note = $inline.Groups[1].Value.Trim() }
            elseif ($prev -match '^#\s*(.+)$' -and $prev -notmatch '\$env:') { $note = $Matches[1].Trim() }
            foreach ($m in [regex]::Matches($line, '\$env:(LARP_[A-Z0-9_]+)\s*=\s*''([^'']*)''')) {
                $name = $m.Groups[1].Value
                if ($set -and $line.IndexOf('#') -ge 0 -and $line.IndexOf('#') -lt $m.Index) { continue }
                if ($set) {
                    $result[$name] = [pscustomobject]@{ Name = $name; Default = $m.Groups[2].Value; Note = $note }
                } elseif (-not $result.Contains($name)) {
                    $result[$name] = [pscustomobject]@{ Name = $name; Default = ''; Note = $note }
                }
            }
        }
        $prev = $line
    }
    # Paths and ownership the launch script works out itself: not options.
    foreach ($n in 'LARP_CACHE_DIR', 'LARP_DATA_DIR', 'LARP_SHADER_REPLACE', 'LARP_DLSS_PATH', 'LARP_FSR_PATH',
                   'LARP_XESS_PATH', 'LARP_OWNED', 'LARP_CPU_SAMPLE_OUT') { $result.Remove($n) }
    return $result
}
$Switches = Read-LaunchSwitches

function Read-Overrides {
    $o = [ordered]@{}
    if (Test-Path -LiteralPath $OverPath) {
        foreach ($line in [IO.File]::ReadAllLines($OverPath)) {
            if ($line -match '^\s*(LARP_[A-Z0-9_]+)\s*=\s*(.*?)\s*$') { $o[$Matches[1]] = $Matches[2] }
        }
    }
    return $o
}
$Overrides = Read-Overrides
function Save-Overrides {
    $lines = @(
        '; Written by Larp Launcher: the LARP_ switches that differ from bin\launch.ps1, read by it last.',
        '; NAME = value sets a switch; NAME = (nothing after it) turns one launch.ps1 sets off.',
        '; Delete this file to go back to launch.ps1 as it is.')
    foreach ($k in $Overrides.Keys) { $lines += "$k = $($Overrides[$k])" }
    Write-Text $OverPath (($lines -join "`r`n") + "`r`n")
}
function Get-Env([string]$Name) {
    if ($Overrides.Contains($Name)) { return $Overrides[$Name] }
    if ($Switches.Contains($Name)) { return $Switches[$Name].Default }
    return ''
}
function Set-Env([string]$Name, [string]$Value) {
    $default = if ($Switches.Contains($Name)) { $Switches[$Name].Default } else { '' }
    if ($Value -eq $default) { $Overrides.Remove($Name) } else { $Overrides[$Name] = $Value }
    Save-Overrides
}

# The launcher's own choices.
$State = [ordered]@{ console = 'x'; intro = '0'; prewarm = '1' }
if (Test-Path -LiteralPath $StatePath) {
    foreach ($line in [IO.File]::ReadAllLines($StatePath)) {
        if ($line -match '^\s*([a-z_]+)\s*=\s*(.*?)\s*$') { $State[$Matches[1]] = $Matches[2] }
    }
}
function Save-State {
    $lines = @('; Larp Launcher''s own choices.')
    foreach ($k in $State.Keys) { $lines += "$k = $($State[$k])" }
    Write-Text $StatePath (($lines -join "`r`n") + "`r`n")
}

# ------------------------------------------------------------------------------------------------
# The options
# ------------------------------------------------------------------------------------------------
function Opt {
    param($Page, $Group, $Label, $Desc, $Kind = 'toggle', $Store = 'env', $Key, $On = '1', $Off = '', $Choices, $Default)
    [pscustomobject]@{ Page = $Page; Group = $Group; Label = $Label; Desc = $Desc; Kind = $Kind; Store = $Store
        Key = $Key; On = $On; Off = $Off; Choices = $Choices; Default = $Default }
}
function C([string]$Text, $Value) { , @($Text, $Value) }

$Options = @(
    # --- Play ---------------------------------------------------------------------------------
    (Opt Play 'Launch' 'Console' 'The console the game believes it runs on. Series S lowers the game''s own budgets (6-12 GB cards).' choice launcher console -Choices @((C 'Xbox Series X' 'x'), (C 'Xbox Series S' 's')))
    (Opt Play 'Launch' 'Intro video' 'Play the game''s intro at start, or go straight to the menu.' toggle launcher intro -On '1' -Off '0')
    (Opt Play 'Launch' 'Shader check before start' 'Prepares shaders and pipelines before the game starts (fast when the cache is warm). Prevents stutter after updates.' toggle launcher prewarm -On '1' -Off '0')
    (Opt Play 'Launch' 'Frame rate' 'Frames a second the game aims for. Wins over the F10 menu''s cap.' choice opt frame_rate -Choices @((C '60 fps' '60'), (C '40 fps' '40'), (C '30 fps' '30')))
    (Opt Play 'Launch' 'Stream budget' 'Memory for streamed textures and geometry. Lower only if your card''s memory fills up (VRAM in the F9 panel).' choice opt stream_budget -Choices @((C 'Series X (6236 MB)' '6236'), (C 'Game default' 'default'), (C '5000 MB' '5000'), (C '4000 MB' '4000'), (C '3000 MB' '3000'), (C '2000 MB' '2000')))
    (Opt Play 'Launch' 'Render scale' 'Internal resolution for FSR / DLSS. "In-game" leaves it to the F10 menu.' choice opt upscaler_scale -Choices @((C 'In-game (F10)' 'default'), (C 'Native 1.0' '1.0'), (C 'Quality 0.667' '0.667'), (C '0.75' '0.75'), (C 'Balanced 0.58' '0.58'), (C 'Performance 0.5' '0.5')))
    (Opt Play 'Launch' 'Performance panel at start' 'The F9 panel when the game starts. F9 cycles Full, Medium, Small and Off while you play.' choice env LARP_PERF_OVERLAY -Choices @((C 'Off' ''), (C 'Small' 'mini'), (C 'Medium' '1'), (C 'Full' 'full')))

    # --- Graphics ------------------------------------------------------------------------------
    (Opt Graphics 'Image' 'Depth of field' 'The game''s depth-of-field blur. Off is sharper and costs nothing.' choice env LARP_DOF -Choices @((C 'Off' 'off'), (C 'Game' '')))
    (Opt Graphics 'Image' 'No aim vignette' 'No vignette or exposure change when aiming or moving fast (also fixes the aim stutter).' toggle env LARP_NO_AIM_VIGNETTE)
    (Opt Graphics 'Image' 'No vignette' 'Removes the dark screen edges everywhere.' toggle env LARP_NO_VIGNETTE)
    (Opt Graphics 'Image' 'No lens flare' 'Removes lens flares.' toggle env LARP_NO_LENS_FLARE)
    (Opt Graphics 'Image' 'Texture filtering' 'Anisotropic filtering: sharper roads and ground at angles.' choice env LARP_ANISOTROPY -Choices @((C '16x' '16'), (C '8x' '8'), (C 'Game' '')))
    (Opt Graphics 'Image' 'Canopy outline fix' 'No dark stair-stepped outlines above tree canopies (shader cache change).' toggle env LARP_KILLS_GO_ON -On 'all')
    (Opt Graphics 'Image' 'Luma sharpen' 'Extra sharpening after upscaling.' choice env LARP_LUMASHARPEN -Choices @((C 'Off' ''), (C 'Light 0.3' '0.3'), (C 'Medium 0.5' '0.5'), (C 'Strong 1.0' '1.0')))
    (Opt Graphics 'Image' 'Vibrance' 'Colour saturation of the less saturated colours.' choice env LARP_VIBRANCE -Choices @((C 'Off' ''), (C '+0.1' '0.1'), (C '+0.2' '0.2'), (C '+0.3' '0.3'), (C '-0.1' '-0.1')))
    (Opt Graphics 'Image' 'HDR10 output' 'HDR output (also in F10).' toggle env LARP_HDR)
    (Opt Graphics 'Upscaling' 'FSR sharpening' 'FSR''s own sharpening. A fixed value locks the F10 row.' choice env LARP_SHARPENING -Choices @((C 'In-game (F10)' ''), (C '0.2' '0.2'), (C '0.4' '0.4'), (C '0.6' '0.6'), (C '0.8' '0.8')))
    (Opt Graphics 'Upscaling' 'FSR reactive mask' 'Less ghosting on rain, particles, glass and vehicle lights.' toggle env LARP_FSR_REACTIVE -On '1' -Off '0')
    (Opt Graphics 'Upscaling' 'Reactive mask strength' 'How strongly the reactive mask applies (default 0.8).' choice env LARP_FSR_REACTIVE_SCALE -Choices @((C '0.8' '0.8'), (C '0.5' '0.5'), (C '1.0' '1.0'), (C '1.5' '1.5')))
    (Opt Graphics 'Upscaling' 'Ray Regeneration (RX 9000)' 'AMD''s ray-tracing denoiser. RDNA 4 cards only.' choice env LARP_FSR_RR -Choices @((C 'Off' '0'), (C 'Auto' 'auto')))
    (Opt Graphics 'Frame generation' 'FSR frame generation version' '4.0.2 has fewer artifacts; 3.1.6 is softer in motion.' choice env LARP_FSR_FG_VERSION -Choices @((C 'FSR 4.0.2' '4.0.2'), (C 'FSR 3.1.6' '3.1.6')))
    (Opt Graphics 'Frame generation' 'AMD frame pacing presenter' 'Driver-assisted frame pacing for frame generation (Adrenalin 26.10.1+). Turn off if the GPU crashes with frame generation on.' toggle env LARP_FSR_FG_SWAPCHAIN_VERSION -On '4.0')
    (Opt Graphics 'Frame generation' 'Sharp HUD over generated frames' 'The HUD drawn over every real and generated frame.' toggle env LARP_FSR_FG_UI)
    (Opt Graphics 'Frame generation' 'AMD presents generated frames' 'Frame generation through AMD''s own swap chain, which paces the generated frames.' toggle env LARP_FSR_FG_PROXY)
    (Opt Graphics 'World' 'Weather fix' 'The fix for the stuck weather and season cycle. Never both.' envmulti -Choices @(
        (C 'Verified (recommended)' @{ LARP_WEATHER_VERIFIED = '1'; LARP_WEATHER_FIX = '' }),
        (C 'Dynamic (sov87)' @{ LARP_WEATHER_VERIFIED = ''; LARP_WEATHER_FIX = '1' }),
        (C 'Off' @{ LARP_WEATHER_VERIFIED = ''; LARP_WEATHER_FIX = '' })))

    # --- Performance ---------------------------------------------------------------------------
    (Opt Performance 'Frame pacing' 'Anti-Lag 2' 'Lower input latency.' toggle env LARP_ANTILAG2)
    (Opt Performance 'Frame pacing' 'Anti-Lag 2 with frame generation' 'Keeps Anti-Lag 2 on while FSR frame generation runs.' toggle env LARP_ANTILAG2_FG)
    (Opt Performance 'Frame pacing' 'Even pacing' 'No catch-up frames after a slow one (frame generation shows those as judder).' toggle env LARP_EVEN_PACING)
    (Opt Performance 'Frame pacing' 'Timer resolution' 'Windows timer tick for tighter frame and audio wakes.' choice env LARP_TIMER_RES_US -Choices @((C '0.5 ms' '500'), (C '1 ms' '1000'), (C 'Windows default' '')))
    (Opt Performance 'GPU' 'Async compute' 'Off was 7-9% faster on an RX 9070 XT in the RC 3 bench.' toggle env LARP_ASYNC_COMPUTE -On '' -Off '0')
    (Opt Performance 'GPU' 'Fast ray-tracing structures' 'Ray-tracing structures built for faster tracing.' toggle env LARP_RT_FAST_TRACE)
    (Opt Performance 'GPU' 'Ray-tracing structure cache' 'A reloaded structure with the same inputs reuses the built one.' toggle env LARP_RT_STRUCT_CACHE)
    (Opt Performance 'GPU' 'Memory alias sharing' 'Saves about 650 MB of VRAM and 760 MB of RAM on 16 GB cards.' toggle env LARP_ALIAS_SHARE)
    (Opt Performance 'GPU' 'Copies on the graphics queue' 'Small copies on the graphics queue: no cross-queue stalls.' toggle env LARP_COPY_ON_GRAPHICS)
    (Opt Performance 'GPU' 'Wave32 mesh shaders' 'Native Wave32 mesh shaders (RDNA 4 gain; shader cache change).' toggle env LARP_MESH_WAVE32)
    (Opt Performance 'GPU' 'Direct-write upload heap' 'Needs Resizable BAR / SAM; falls back to copies without.' toggle env LARP_FEED_DIRECT)
    (Opt Performance 'GPU' 'Scalar compute loads' 'AMD scalar loads in compute shaders (shader cache change).' toggle env LARP_UNIFORM_LOADS)
    (Opt Performance 'GPU' 'Native half-precision' 'Native FP16 narrowing (shader cache change).' choice env LARP_F16_NATIVE -Choices @((C 'Hardware, exact rounding' 'hw-rne'), (C 'Hardware' 'hw'), (C 'Software, bit-exact' '1'), (C 'Off' '')))
    (Opt Performance 'GPU' 'RDNA float forms' 'RDNA float instruction forms (shader cache change).' choice env LARP_RDNA_FLOAT -Choices @((C 'All (0xf)' '0xf'), (C 'Off' '')))
    (Opt Performance 'GPU' 'Coalesce command list sends' 'Coalesces pre-submission graphics copy and sync lists into one ExecuteCommandLists call.' toggle env LARP_COALESCE_SENDS)
    (Opt Performance 'GPU' 'Fast GI shaders' 'Enables fast global illumination shader path (RDNA 4 optimization).' toggle env LARP_GI_FAST)
    (Opt Performance 'Streaming' 'File prefetch' 'File reads preloaded into the Windows cache (for 32 GB of RAM or more).' choice env LARP_DSTORAGE_PREFETCH_MB -Choices @((C '2 GB' '2048'), (C '1 GB' '1024'), (C '4 GB' '4096'), (C 'Off' '')))
    (Opt Performance 'Streaming' 'DirectStorage workers' 'Reader threads for the game''s files.' choice env LARP_DSTORAGE_WORKERS -Choices @((C '8' '8'), (C '4' '4'), (C '12' '12')))
    (Opt Performance 'Streaming' 'Buffered file reads' 'Off by default: on 32 GB, buffered reads caused aiming stutter.' toggle env LARP_FILES_BUFFERED)
    (Opt Performance 'Streaming' 'Adaptive streaming pool' 'The pool starts at its floor and grows only when the card has room.' toggle env LARP_STREAM_AUTO)
    (Opt Performance 'Streaming' 'Streaming pool floor' 'Lower than 3600 left ground and trees missing.' choice env LARP_STREAM_FLOOR_MB -Choices @((C '3600 MB' '3600'), (C '4500 MB' '4500'), (C '3000 MB' '3000')))
    (Opt Performance 'Streaming' 'Full-speed texture streaming' 'No cap on how much mip work a frame does.' toggle env LARP_MIPS_BUDGET_MS -On '0')
    (Opt Performance 'Pipelines' 'Compile with every core' 'Pipeline compiling on all logical cores (faster menu and shader check).' toggle env LARP_PRELOAD_THREADS -On 'max')
    (Opt Performance 'Pipelines' 'Preload every known pipeline' 'Every pipeline drawn before is made at the menu: longer menu, no freeze at world entry.' toggle env LARP_PRELOAD_HOT_MAX -On 'all')
    (Opt Performance 'Pipelines' 'Keep pipelines of earlier runs' 'Pipelines drawn in earlier runs made at the menu and kept.' toggle env LARP_KEEP_USED)
    (Opt Performance 'Pipelines' 'Skip draws of new pipelines' 'A draw is skipped (up to 1.5 s) while its pipeline is made, instead of a freeze.' toggle env LARP_PIPELINE_SKIP_MS -On '1500')
    (Opt Performance 'CPU' 'Thread priority clamp' 'The game''s threads at above normal at most (fewer 50 ms+ frames).' toggle env LARP_TITLE_PRIO_CLAMP)
    (Opt Performance 'CPU' 'Raised recording threads' 'Render and recording threads at the job pools'' priority.' toggle env LARP_RECORD_SIDE)
    (Opt Performance 'CPU' 'Send lists as prepared' 'Command lists sent in groups as each is prepared (about 0.5 ms earlier on the GPU).' toggle env LARP_SEND_AS_PREPARED)
    (Opt Performance 'CPU' 'Audio off the mixer thread' 'Opus decoding and reverb on their own threads.' toggle env LARP_AUDIO_OFFLOAD)
    (Opt Performance 'CPU' 'Match the monitor' 'Below-4K monitors: the game outputs at the monitor''s size.' toggle env LARP_MATCH_MONITOR)

    # --- Stability -----------------------------------------------------------------------------
    (Opt Stability 'Hangs and crashes' 'GPU wait guard' 'A removed device or 30 s wait ends the run with a reason instead of hanging.' toggle env LARP_CARD_WAIT)
    (Opt Stability 'Hangs and crashes' 'Hook crash guard' 'Faults in the layer''s hooks are caught.' toggle env LARP_HOOK_CATCH)
    (Opt Stability 'Hangs and crashes' 'Record-set guard' 'Guard on the game''s 16-bit record-set overflow.' toggle env LARP_RECSET_GUARD)
    (Opt Stability 'Hangs and crashes' 'Range-allocator fix' 'Fixes a race that hangs the frame until the 30 s watchdog.' toggle env LARP_RANGE_LOCK)
    (Opt Stability 'Hangs and crashes' 'View-finish fix' 'Fixes an endless probe that ends in the 30 s watchdog.' toggle env LARP_VIEW_FINISH_GUARD)
    (Opt Stability 'Hangs and crashes' 'Feed the watchdog' 'The game''s watchdog is fed while one of the layer''s own waits is open.' toggle env LARP_FEED_ON_STALL)
    (Opt Stability 'Picture' 'Shadow pipeline wait' 'Shadow draws wait for their pipeline (fixes far-shadow flicker on AMD).' toggle env LARP_SHADOW_WAIT -On '' -Off '0')
    (Opt Stability 'Picture' 'Tiles after copies' 'Texture tile mappings wait for the copies before them.' toggle env LARP_TILES_AFTER_COPIES -On '' -Off '0')
    (Opt Stability 'Picture' 'Reset after loading' 'A frame reset 5 s after a load (fixes shadow and light flicker after loads).' toggle env LARP_LOAD_RESET)
    (Opt Stability 'Memory' 'Free orphaned copies' 'Host copies of buffers the game freed are released after 8 idle frames.' toggle env LARP_MEMORY_ORPHANS)
    (Opt Stability 'Memory' 'Audio memory kept resident' 'No audio misses after long sessions.' toggle env LARP_AUDIO_LOCK)
    (Opt Stability 'Diagnostics' 'Hitch log' 'Frames longer than this are written to logs\play.log.' choice env LARP_HITCH_MS -Choices @((C '40 ms' '40'), (C '60 ms' '60'), (C '100 ms' '100'), (C 'Off' '')))
    (Opt Stability 'Diagnostics' 'VRAM log' 'A breakdown of the card''s memory every 10 s in the log.' toggle env LARP_MEM_LOG)

    # --- Controls ------------------------------------------------------------------------------
    (Opt Controls 'Driving' 'Keyboard driving' 'W and S are gas and brake at the wheel. Off: the mouse buttons.' toggle ctl keyboard_driving -On '1' -Off '0' -Default '1')
    (Opt Controls 'Driving' 'Vehicle camera auto-center' 'The camera swings back behind the car.' choice ctl vehicle_auto_center -Choices @((C 'Off' '0'), (C 'Auto (after 1.5 s)' 'auto'), (C 'On' '1')) -Default '1')
    (Opt Controls 'Driving' 'Auto-center off at every start' 'LarpKeys sets auto-center back to off whenever the game starts.' toggle keys auto_center_off_at_start -On '1' -Off '0' -Default '1')
    (Opt Controls 'Driving' 'Radio volume' 'Alt + mouse wheel in a vehicle changes it in steps of 10 %. The wheel alone still turns the radio on and off.' choice ctl radio_volume -Choices @((C '100 %' '100'), (C '90 %' '90'), (C '80 %' '80'), (C '70 %' '70'), (C '60 %' '60'), (C '50 %' '50'), (C '40 %' '40'), (C '30 %' '30'), (C '20 %' '20'), (C '10 %' '10'), (C '0 %' '0')) -Default '100')
    (Opt Controls 'Keys' 'F5 opens the Kerosene menu' 'F5 works like F4, and larp''s force on-foot switch is gone (it took the gas off W).' toggle keys f5_opens_menu -On '1' -Off '0' -Default '1')
    (Opt Controls 'Keys' 'F8 does nothing' 'larp''s F8 auto-center switch is off.' toggle keys f8_off -On '1' -Off '0' -Default '1')
    (Opt Controls 'Mouse' 'Mouse camera' 'Direct 1:1 camera, or the old right-stick emulation.' choice env LARP_MOUSE_CAMERA -Choices @((C 'Direct 1:1' ''), (C 'Right stick' 'stick')))
    (Opt Controls 'Mouse' 'Mouse sensitivity' 'Look sensitivity ([ and ] also change it in the game).' choice ctl sensitivity -Choices @((C '0.5' '0.5'), (C '0.75' '0.75'), (C '1.0' '1.0'), (C '1.25' '1.25'), (C '1.5' '1.5'), (C '2.0' '2.0')) -Default '1.0')
    (Opt Controls 'Mouse' 'Invert look' 'Mouse up looks down.' toggle ctl invert_y -On '1' -Off '0' -Default '0')
    (Opt Controls 'Mouse' 'Invert wheel' 'Reverses the mouse wheel.' toggle ctl wheel_invert -On '1' -Off '0' -Default '0')
    (Opt Controls 'Mouse' 'Left click melee' 'Unarmed, the left button punches.' toggle ctl lmb_melee -On '1' -Off '0' -Default '1')
    (Opt Controls 'Mouse' 'Steering ramp' 'A/D steering eases in instead of full lock at once.' toggle ctl steer_ramp -On '1' -Off '0' -Default '1')
    (Opt Controls 'Mouse' 'Photo mode zoom direction' 'In photo mode the wheel zooms (Z / X). Swap it if wheel up zooms out.' choice env LARP_PHOTO_ZOOM_INVERT -Choices @((C 'Wheel up zooms in' ''), (C 'Swapped' '1')))
    (Opt Controls 'Pad' 'DualSense triggers' 'Adaptive triggers on a DualSense pad.' toggle env LARP_DS_TRIGGERS)
    (Opt Controls 'Pad' 'Button prompts' 'Which button icons the game shows.' choice env LARP_PROMPTS -Choices @((C 'Auto' 'auto'), (C 'Game' '')))

    # --- Mods ----------------------------------------------------------------------------------
    (Opt Mods 'Loaded mods' 'Kerosene' 'The Kerosene mod menu (F4 / F5, pad RB + d-pad left).' file file -Key 'mods\Kerosene.asi')
    (Opt Mods 'Loaded mods' 'LarpKeys' 'The F5 / F8 helper.' file file -Key 'mods\LarpKeys.dll')
    (Opt Mods 'Loaded mods' 'ViceHook' 'The plugin host Kerosene needs.' file file -Key 'mods\ViceHook.dll')
    (Opt Mods 'Loaded mods' 'Load mods at all' 'Off: larp loads nothing from mods\.' toggle env LARP_NO_MODS -On '' -Off '1')
    (Opt Mods 'Menus' 'larp trainer page' 'The trainer page of the F10 menu.' toggle env LARP_TRAINER)
    (Opt Mods 'Menus' 'larp world page' 'Weather, time, vehicle spawn in the F10 menu.' toggle env LARP_WORLD_MENU)
)

function Get-OptValue($o) {
    switch ($o.Store) {
        'env'      { return (Get-Env $o.Key) }
        'opt'      { $v = Get-IniValue $OptPath $o.Key; if ($null -eq $v) { return $o.Choices[0][1] } else { return $v.ToLowerInvariant() } }
        'ctl'      { $v = Get-IniValue $CtlPath $o.Key
                     if ($null -eq $v -and $o.Key -eq 'sensitivity') { $v = Get-IniValue $CtlPath 'mouse_sensitivity' }
                     if ($null -eq $v) { return $o.Default } else { return $v.ToLowerInvariant() } }
        'keys'     { $v = Get-IniValue $KeysPath $o.Key; if ($null -eq $v) { return $o.Default } else { return $v } }
        'launcher' { return $State[$o.Key] }
        'game'     { $v = Get-IniValue $GamePath $o.Key; if ($null -eq $v) { return 'default' } else { return $v } }
        'file'     { if (Test-Path -LiteralPath (Join-Path $Root $o.Key)) { return '1' } else { return '' } }
    }
}
function Set-OptValue($o, $v) {
    switch ($o.Store) {
        'env'      { Set-Env $o.Key $v }
        'opt'      { Set-IniValue $OptPath $o.Key $v }
        'ctl'      { if ($o.Key -eq 'sensitivity' -and $null -eq (Get-IniValue $CtlPath 'sensitivity') -and $null -ne (Get-IniValue $CtlPath 'mouse_sensitivity')) {
                         Set-IniValue $CtlPath 'mouse_sensitivity' $v } else { Set-IniValue $CtlPath $o.Key $v } }
        'keys'     { Set-IniValue $KeysPath $o.Key $v }
        'launcher' { $State[$o.Key] = $v; Save-State }
        'game'     { Set-IniValue $GamePath $o.Key $v }
        'file'     {
            $on = Join-Path $Root $o.Key
            $off = "$on.off"
            if ($v -eq '1' -and (Test-Path -LiteralPath $off) -and -not (Test-Path -LiteralPath $on)) { Rename-Item -LiteralPath $off -NewName (Split-Path -Leaf $on) }
            if ($v -ne '1' -and (Test-Path -LiteralPath $on)) {
                if (Test-Path -LiteralPath $off) { Remove-Item -LiteralPath $off -Force }
                Rename-Item -LiteralPath $on -NewName (Split-Path -Leaf $off)
            }
        }
    }
}

# The game's own settings (the F10 menu's file): every key with the values its comment lists.
function Read-GameSettings {
    $list = @()
    if (-not (Test-Path -LiteralPath $GamePath)) { return $list }
    $section = ''
    $title = ''; $desc = ''; $values = $null
    foreach ($line in [IO.File]::ReadAllLines($GamePath)) {
        if ($line -match '^\[(.+)\]') { $section = $Matches[1]; continue }
        if ($line -match '^;\s*Values:\s*(.+)$') {
            $text = $Matches[1]
            $cut = $text.IndexOf('. ')
            if ($cut -ge 0) { $text = $text.Substring(0, $cut) }
            $text = $text.TrimEnd('.')
            $values = @()
            foreach ($v in ($text -split ',\s*')) {
                if ($v -match '^(-?\d+) to (-?\d+)$') { $values += ([int]$Matches[1]..[int]$Matches[2] | ForEach-Object { "$_" }) }
                else { $values += $v.Trim() }
            }
            continue
        }
        if ($line -match '^;\s*([^.;]{2,60})\.\s+(.*)$') { $title = $Matches[1].Trim(); $desc = $Matches[2].Trim(); continue }
        if ($line -match '^([a-z0-9_]+)\s*=' -and $values) {
            $key = $Matches[1]
            $label = if ($title) { $title } else { ($key -replace '_', ' ') }
            $group = if ($section -eq 'untested') { 'Experimental (untested by larp)' } else { 'Picture' }
            $choices = @($values | ForEach-Object { , @($(if ($_ -eq 'default') { 'Game default' } else { $_ }), $_) })
            $list += (Opt Game $group $label $desc choice game $key -Choices $choices)
            $values = $null; $title = ''; $desc = ''
        }
    }
    return $list
}
$Options += Read-GameSettings

# ------------------------------------------------------------------------------------------------
# Sessions: length and the median frame time in the world, from logs\play.log
# ------------------------------------------------------------------------------------------------
function Measure-Session([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $null }
    $ansi = [regex]"\x1b\[[0-9;]*m"
    $first = $null; $last = $null
    $presents = New-Object Collections.Generic.List[object]
    $minutes = New-Object Collections.Generic.List[object]
    foreach ($raw in [IO.File]::ReadLines($Path)) {
        $line = $ansi.Replace($raw, '')
        if ($line.Length -lt 28 -or $line[4] -ne '-' -or $line[10] -ne 'T') { continue }
        $t = [datetime]::MinValue
        if (-not [datetime]::TryParse($line.Substring(0, 26), $Inv, [Globalization.DateTimeStyles]::AdjustToUniversal, [ref]$t)) { continue }
        if ($null -eq $first) { $first = $t }
        $last = $t
        if ($line.Contains('times between presents over')) {
            $m = [regex]::Match($line, 'over (\d+) frames: shortest [\d.]+ ms, median ([\d.]+)')
            if ($m.Success) { $presents.Add([pscustomobject]@{ T = $t; N = [int]$m.Groups[1].Value; Ms = [double]::Parse($m.Groups[2].Value, $Inv) }) }
        } elseif ($line.Contains('session watch')) {
            $minutes.Add([pscustomobject]@{ T = $t; World = $line.Contains(': in the world') })
        }
    }
    if ($null -eq $first) { return $null }
    # A 5-second count is in the world when the minute it ends in was (no minute lines at all: every count).
    $use = New-Object Collections.Generic.List[object]
    foreach ($p in $presents) {
        if ($minutes.Count -eq 0) { $use.Add($p); continue }
        $minute = $minutes | Where-Object { $_.T -ge $p.T } | Select-Object -First 1
        if ($minute -and $minute.World) { $use.Add($p) }
    }
    $median = $null
    if ($use.Count -gt 0) {
        $sorted = $use | Sort-Object Ms
        $total = ($sorted | Measure-Object N -Sum).Sum
        $acc = 0
        foreach ($p in $sorted) { $acc += $p.N; if ($acc -ge $total / 2) { $median = $p.Ms; break } }
    }
    [pscustomobject]@{
        When = $first.ToLocalTime(); Seconds = [int]($last - $first).TotalSeconds
        MedianMs = $median; WorldMinutes = @($minutes | Where-Object World).Count
    }
}
function Format-Length([int]$s) {
    if ($s -ge 3600) { return '{0}h {1:00}m' -f [int][math]::Floor($s / 3600), [int][math]::Floor(($s % 3600) / 60) }
    return '{0}m {1:00}s' -f [int][math]::Floor($s / 60), ($s % 60)
}
function Read-Sessions {
    if (-not (Test-Path -LiteralPath $Sessions)) { return @() }
    return @(Import-Csv -LiteralPath $Sessions)
}
function Add-Session($r, $exit) {
    $row = [pscustomobject]@{
        date = $r.When.ToString('yyyy-MM-dd HH:mm', $Inv); seconds = $r.Seconds
        median_ms = $(if ($r.MedianMs) { $r.MedianMs.ToString('0.0', $Inv) } else { '' })
        world_minutes = $r.WorldMinutes; exit = $exit; log_start = $r.When.ToString('o', $Inv)
    }
    $all = @(Read-Sessions) + $row
    $all | Select-Object -Last 200 | Export-Csv -LiteralPath $Sessions -NoTypeInformation
}

if ($SelfTest) {
    "switches from launch.ps1: $($Switches.Count)"
    "overrides: $($Overrides.Count)"
    "options: $($Options.Count) (game settings: $(@($Options | Where-Object Store -eq 'game').Count))"
    foreach ($o in $Options) {
        $v = Get-OptValue $o
        $fits = switch ($o.Kind) {
            'toggle'   { $v -eq $o.On -or $v -eq $o.Off }
            'choice'   { @($o.Choices | Where-Object { "$($_[1])" -eq "$v" }).Count -gt 0 }
            default    { $true }
        }
        if (-not $fits) { "  no choice for: $($o.Store) $($o.Key) = '$v'" }
        if ($o.Store -eq 'env' -and $o.Key -and -not $Switches.Contains($o.Key)) { "  not in launch.ps1: $($o.Key) (now '$v')" }
    }
    $s = Measure-Session $PlayLog
    if ($s) { "last play.log: $(Format-Length $s.Seconds), median $($s.MedianMs) ms, $($s.WorldMinutes) min in the world" }
    if ($WriteTest) {
        # Each kind of store: set, read back, set back. (Only for a copy of the package.)
        foreach ($t in @(@('opt', 'frame_rate', '40'), @('ctl', 'keyboard_driving', '0'), @('ctl', 'sensitivity', '1.25'),
                         @('keys', 'f8_off', '0'), @('game', 'motion_blur', 'on'), @('env', 'LARP_DOF', ''), @('env', 'LARP_HDR', '1'),
                         @('launcher', 'console', 's'), @('file', 'mods\Kerosene.asi', ''))) {
            $o = $Options | Where-Object { $_.Store -eq $t[0] -and $_.Key -eq $t[1] } | Select-Object -First 1
            $before = Get-OptValue $o
            Set-OptValue $o $t[2]; $mid = Get-OptValue $o
            Set-OptValue $o $before; $after = Get-OptValue $o
            '{0,-9} {1,-20} {2,-9} -> {3,-9} -> {4,-9} {5}' -f $t[0], $t[1], "'$before'", "'$mid'", "'$after'", $(if ($mid -eq $t[2] -and $after -eq $before) { 'ok' } else { 'FAILED' })
        }
    }
    exit 0
}

# ------------------------------------------------------------------------------------------------
# The window
# ------------------------------------------------------------------------------------------------
[xml]$Xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Larp Launcher" Width="1200" Height="740" MinWidth="1000" MinHeight="640"
        WindowStartupLocation="CenterScreen" WindowStyle="None" AllowsTransparency="True"
        Background="Transparent" ResizeMode="CanResizeWithGrip" FontFamily="Segoe UI" UseLayoutRounding="True"
        TextOptions.TextFormattingMode="Display">
  <Window.Resources>
    <SolidColorBrush x:Key="Ink" Color="#EAF1FF"/>
    <SolidColorBrush x:Key="Dim" Color="#8EA3C8"/>
    <SolidColorBrush x:Key="Faint" Color="#5B6F96"/>
    <SolidColorBrush x:Key="Accent" Color="#3D8BFF"/>
    <SolidColorBrush x:Key="Card" Color="#0F1E3F"/>
    <SolidColorBrush x:Key="CardHover" Color="#142851"/>
    <SolidColorBrush x:Key="Line" Color="#1E3566"/>

    <Style x:Key="Nav" TargetType="RadioButton">
      <Setter Property="Foreground" Value="#8EA3C8"/>
      <Setter Property="FontFamily" Value="Bahnschrift"/>
      <Setter Property="FontSize" Value="14"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Margin" Value="0,2"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="RadioButton">
            <Border x:Name="B" Background="Transparent" CornerRadius="8" Padding="18,11">
              <Grid>
                <Border x:Name="Bar" Width="3" HorizontalAlignment="Left" Margin="-18,2,0,2" CornerRadius="2" Background="#3D8BFF" Visibility="Hidden"/>
                <ContentPresenter VerticalAlignment="Center"/>
              </Grid>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter TargetName="B" Property="Background" Value="#0F1E3F"/>
                <Setter Property="Foreground" Value="#EAF1FF"/>
              </Trigger>
              <Trigger Property="IsChecked" Value="True">
                <Setter TargetName="B" Property="Background" Value="#132A57"/>
                <Setter TargetName="Bar" Property="Visibility" Value="Visible"/>
                <Setter Property="Foreground" Value="#FFFFFF"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key="Switch" TargetType="CheckBox">
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="CheckBox">
            <Grid Width="46" Height="24" Background="Transparent">
              <Border x:Name="Track" CornerRadius="12" Background="#1A2C55" BorderBrush="#2A4380" BorderThickness="1"/>
              <Ellipse x:Name="Knob" Width="16" Height="16" Fill="#8EA3C8" HorizontalAlignment="Left" Margin="4,0,0,0"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsChecked" Value="True">
                <Setter TargetName="Track" Property="Background" Value="#3D8BFF"/>
                <Setter TargetName="Track" Property="BorderBrush" Value="#5FA0FF"/>
                <Setter TargetName="Knob" Property="Fill" Value="#FFFFFF"/>
                <Setter TargetName="Knob" Property="HorizontalAlignment" Value="Right"/>
                <Setter TargetName="Knob" Property="Margin" Value="0,0,4,0"/>
              </Trigger>
              <Trigger Property="IsEnabled" Value="False">
                <Setter Property="Opacity" Value="0.4"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key="ComboToggle" TargetType="ToggleButton">
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="ToggleButton">
            <Border x:Name="B" CornerRadius="8" Background="#14264C" BorderBrush="#2A4380" BorderThickness="1">
              <Path HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,12,0" Data="M0,0 L4,4 L8,0" Stroke="#8EA3C8" StrokeThickness="1.6"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#3D8BFF"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="ComboBox">
      <Style.Triggers><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.4"/></Trigger></Style.Triggers>
      <Setter Property="Foreground" Value="#EAF1FF"/>
      <Setter Property="FontSize" Value="13"/>
      <Setter Property="Height" Value="34"/>
      <Setter Property="MinWidth" Value="200"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="ComboBox">
            <Grid>
              <ToggleButton Style="{StaticResource ComboToggle}" IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}" Focusable="False"/>
              <ContentPresenter Margin="12,0,30,0" VerticalAlignment="Center" IsHitTestVisible="False"
                                Content="{TemplateBinding SelectionBoxItem}" ContentTemplate="{TemplateBinding SelectionBoxItemTemplate}"/>
              <Popup IsOpen="{TemplateBinding IsDropDownOpen}" Placement="Bottom" AllowsTransparency="True" Focusable="False" PopupAnimation="Fade">
                <Border Background="#0F1E3F" BorderBrush="#2A4380" BorderThickness="1" CornerRadius="8" Margin="0,4,0,0"
                        MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}" MaxHeight="320">
                  <ScrollViewer VerticalScrollBarVisibility="Auto"><StackPanel IsItemsHost="True" Margin="4"/></ScrollViewer>
                </Border>
              </Popup>
            </Grid>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="ComboBoxItem">
      <Setter Property="Foreground" Value="#C9D6F0"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="ComboBoxItem">
            <Border x:Name="B" CornerRadius="6" Padding="10,7" Background="Transparent"><ContentPresenter/></Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsHighlighted" Value="True"><Setter TargetName="B" Property="Background" Value="#1D3A75"/></Trigger>
              <Trigger Property="IsSelected" Value="True"><Setter Property="Foreground" Value="#FFFFFF"/><Setter Property="FontWeight" Value="SemiBold"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style TargetType="TextBox">
      <Setter Property="Foreground" Value="#EAF1FF"/>
      <Setter Property="Background" Value="#14264C"/>
      <Setter Property="BorderBrush" Value="#2A4380"/>
      <Setter Property="CaretBrush" Value="#EAF1FF"/>
      <Setter Property="Padding" Value="8,6"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="TextBox">
            <Border CornerRadius="8" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1">
              <ScrollViewer x:Name="PART_ContentHost" Margin="{TemplateBinding Padding}"/>
            </Border>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>

    <Style x:Key="Ghost" TargetType="Button">
      <Setter Property="Foreground" Value="#C9D6F0"/>
      <Setter Property="FontSize" Value="13"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="B" CornerRadius="8" Background="#14264C" BorderBrush="#2A4380" BorderThickness="1" Padding="14,7">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="BorderBrush" Value="#3D8BFF"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="Chrome" TargetType="Button">
      <Setter Property="Foreground" Value="#8EA3C8"/>
      <Setter Property="Width" Value="46"/>
      <Setter Property="Height" Value="34"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="B" Background="Transparent" CornerRadius="6"><ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/></Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="B" Property="Background" Value="#1A2C55"/><Setter Property="Foreground" Value="#FFFFFF"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="Play" TargetType="Button">
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="B" CornerRadius="10" Width="230" Height="64">
              <Border.Background>
                <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                  <GradientStop Color="#4C9BFF" Offset="0"/>
                  <GradientStop Color="#1F5FE0" Offset="1"/>
                </LinearGradientBrush>
              </Border.Background>
              <Border.Effect><DropShadowEffect Color="#3D8BFF" BlurRadius="28" ShadowDepth="0" Opacity="0.55"/></Border.Effect>
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True">
                <Setter TargetName="B" Property="Background">
                  <Setter.Value>
                    <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                      <GradientStop Color="#66ADFF" Offset="0"/>
                      <GradientStop Color="#2B6DF0" Offset="1"/>
                    </LinearGradientBrush>
                  </Setter.Value>
                </Setter>
              </Trigger>
              <Trigger Property="IsEnabled" Value="False">
                <Setter TargetName="B" Property="Background" Value="#1A2C55"/>
                <Setter TargetName="B" Property="Effect" Value="{x:Null}"/>
              </Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="ScrollBar">
      <Setter Property="Width" Value="8"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="ScrollBar">
            <Track x:Name="PART_Track" IsDirectionReversed="True">
              <Track.Thumb>
                <Thumb>
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb"><Border CornerRadius="4" Background="#24406F" Margin="1,0"/></ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Border CornerRadius="14" BorderBrush="#1E3566" BorderThickness="1" ClipToBounds="True">
    <Border.Background>
      <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
        <GradientStop Color="#071430" Offset="0"/>
        <GradientStop Color="#040A1C" Offset="1"/>
      </LinearGradientBrush>
    </Border.Background>
    <Grid>
      <Grid.RowDefinitions>
        <RowDefinition Height="64"/>
        <RowDefinition Height="*"/>
        <RowDefinition Height="104"/>
      </Grid.RowDefinitions>

      <!-- glows -->
      <Ellipse Grid.RowSpan="3" Width="900" Height="700" HorizontalAlignment="Right" VerticalAlignment="Top" Margin="0,-380,-260,0" IsHitTestVisible="False">
        <Ellipse.Fill>
          <RadialGradientBrush>
            <GradientStop Color="#552E6CFF" Offset="0"/>
            <GradientStop Color="#002E6CFF" Offset="1"/>
          </RadialGradientBrush>
        </Ellipse.Fill>
      </Ellipse>
      <Ellipse Grid.RowSpan="3" Width="700" Height="520" HorizontalAlignment="Left" VerticalAlignment="Bottom" Margin="-200,0,0,-300" IsHitTestVisible="False">
        <Ellipse.Fill>
          <RadialGradientBrush>
            <GradientStop Color="#3300A3FF" Offset="0"/>
            <GradientStop Color="#0000A3FF" Offset="1"/>
          </RadialGradientBrush>
        </Ellipse.Fill>
      </Ellipse>

      <!-- title bar -->
      <Grid x:Name="TitleBar" Grid.Row="0" Background="Transparent">
        <StackPanel Orientation="Horizontal" VerticalAlignment="Center" Margin="28,0,0,0">
          <Border Width="30" Height="30" CornerRadius="8">
            <Border.Background>
              <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
                <GradientStop Color="#5FA8FF" Offset="0"/><GradientStop Color="#1F5FE0" Offset="1"/>
              </LinearGradientBrush>
            </Border.Background>
            <TextBlock Text="L" FontFamily="Bahnschrift" FontWeight="Bold" FontSize="17" Foreground="White" HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <TextBlock Text="LARP" FontFamily="Bahnschrift" FontWeight="SemiBold" FontSize="20" Foreground="#EAF1FF" Margin="12,0,0,0" VerticalAlignment="Center"/>
          <TextBlock x:Name="BuildText" FontFamily="Bahnschrift" FontSize="13" Foreground="#5B6F96" Margin="12,3,0,0" VerticalAlignment="Center"/>
        </StackPanel>
        <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" VerticalAlignment="Center" Margin="0,0,14,0">
          <Button x:Name="MinBtn" Style="{StaticResource Chrome}"><Path Data="M0,0 L10,0" Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" StrokeThickness="1.4"/></Button>
          <Button x:Name="CloseBtn" Style="{StaticResource Chrome}"><Path Data="M0,0 L10,10 M10,0 L0,10" Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}" StrokeThickness="1.4"/></Button>
        </StackPanel>
      </Grid>

      <!-- body -->
      <Grid Grid.Row="1">
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width="230"/>
          <ColumnDefinition Width="*"/>
        </Grid.ColumnDefinitions>
        <StackPanel x:Name="Nav" Grid.Column="0" Margin="16,10,14,0"/>
        <Border Grid.Column="1" Margin="0,0,22,0" CornerRadius="14" Background="#660A1733" BorderBrush="#162A55" BorderThickness="1">
          <ScrollViewer x:Name="Scroll" VerticalScrollBarVisibility="Auto" Padding="30,24,24,24">
            <StackPanel x:Name="Page"/>
          </ScrollViewer>
        </Border>
      </Grid>

      <!-- bottom bar: status, the last session, play -->
      <Grid Grid.Row="2" Margin="28,14,22,18">
        <Grid.ColumnDefinitions>
          <ColumnDefinition Width="*"/>
          <ColumnDefinition Width="Auto"/>
          <ColumnDefinition Width="Auto"/>
        </Grid.ColumnDefinitions>
        <StackPanel Grid.Column="0" VerticalAlignment="Center">
          <TextBlock x:Name="StatusText" FontFamily="Bahnschrift" FontSize="15" Foreground="#EAF1FF"/>
          <TextBlock x:Name="StatusSub" FontSize="12" Foreground="#5B6F96" Margin="0,3,0,0" TextTrimming="CharacterEllipsis"/>
        </StackPanel>
        <Border x:Name="Report" Grid.Column="1" VerticalAlignment="Center" Margin="0,0,22,0" Padding="18,10" CornerRadius="10" Background="#0F1E3F" BorderBrush="#1E3566" BorderThickness="1">
          <StackPanel Orientation="Horizontal">
            <StackPanel Margin="0,0,24,0">
              <TextBlock Text="LAST SESSION" FontFamily="Bahnschrift" FontSize="10.5" Foreground="#5B6F96"/>
              <TextBlock x:Name="RepLength" FontFamily="Bahnschrift" FontSize="20" Foreground="#EAF1FF" Text="-"/>
            </StackPanel>
            <Border Width="1" Background="#1E3566" Margin="0,2,24,2"/>
            <StackPanel>
              <TextBlock Text="MEDIAN FRAME" FontFamily="Bahnschrift" FontSize="10.5" Foreground="#5B6F96"/>
              <StackPanel Orientation="Horizontal">
                <TextBlock x:Name="RepMs" FontFamily="Bahnschrift" FontSize="20" Foreground="#EAF1FF" Text="-"/>
                <TextBlock x:Name="RepFps" FontFamily="Bahnschrift" FontSize="13" Foreground="#6FB0FF" Margin="8,0,0,2" VerticalAlignment="Bottom"/>
              </StackPanel>
            </StackPanel>
          </StackPanel>
        </Border>
        <Button x:Name="PlayBtn" Grid.Column="2" Style="{StaticResource Play}">
          <TextBlock x:Name="PlayText" Text="PLAY" FontFamily="Bahnschrift" FontWeight="SemiBold" FontSize="24" Foreground="White"/>
        </Button>
      </Grid>
    </Grid>
  </Border>
</Window>
'@
$Win = [Windows.Markup.XamlReader]::Load((New-Object Xml.XmlNodeReader $Xaml))
$ui = @{}
foreach ($n in 'TitleBar', 'BuildText', 'MinBtn', 'CloseBtn', 'Nav', 'Scroll', 'Page', 'StatusText', 'StatusSub', 'Report',
                'RepLength', 'RepMs', 'RepFps', 'PlayBtn', 'PlayText') { $ui[$n] = $Win.FindName($n) }
$ico = Join-Path $PSScriptRoot 'larp.ico'
if (Test-Path -LiteralPath $ico) { $Win.Icon = [Windows.Media.Imaging.BitmapFrame]::Create([Uri]$ico) }
$Dot = " $([char]0x00B7) "
$ui.BuildText.Text = "$Build $Dot Community AMD build"
$ui.TitleBar.Add_MouseLeftButtonDown({ $Win.DragMove() })
$ui.MinBtn.Add_Click({ $Win.WindowState = 'Minimized' })
$ui.CloseBtn.Add_Click({ $Win.Close() })

$Brush = @{}
foreach ($k in 'Ink', 'Dim', 'Faint', 'Accent', 'Card', 'CardHover', 'Line') { $Brush[$k] = $Win.Resources[$k] }
$Running = $false
$CurrentPage = 'Play'

function New-Text([string]$Text, [double]$Size = 13, $Brush = $null, [string]$Font = 'Segoe UI', [string]$Weight = 'Normal') {
    $t = New-Object Windows.Controls.TextBlock
    $t.Text = $Text; $t.FontSize = $Size; $t.FontFamily = $Font; $t.FontWeight = $Weight
    $t.TextWrapping = 'Wrap'
    $t.Foreground = $(if ($Brush) { $Brush } else { $script:Brush.Ink })
    return $t
}

# One option: its name and what it does at the left, its control at the right.
function New-OptionRow($o) {
    $card = New-Object Windows.Controls.Border
    $card.CornerRadius = 10; $card.Padding = '18,12'; $card.Margin = '0,0,0,6'
    $card.Background = $Brush.Card
    $card.Add_MouseEnter({ $this.Background = $script:Brush.CardHover })
    $card.Add_MouseLeave({ $this.Background = $script:Brush.Card })
    $g = New-Object Windows.Controls.Grid
    $c0 = New-Object Windows.Controls.ColumnDefinition; $c0.Width = '*'
    $c1 = New-Object Windows.Controls.ColumnDefinition; $c1.Width = 'Auto'
    $g.ColumnDefinitions.Add($c0); $g.ColumnDefinitions.Add($c1)
    $left = New-Object Windows.Controls.StackPanel
    $left.Margin = '0,0,24,0'; $left.VerticalAlignment = 'Center'
    $null = $left.Children.Add((New-Text $o.Label 14 $Brush.Ink 'Segoe UI' 'SemiBold'))
    if ($o.Desc) { $d = New-Text $o.Desc 12 $Brush.Dim; $d.Margin = '0,3,0,0'; $null = $left.Children.Add($d) }
    if ($o.Store -eq 'env') {
        $k = New-Text $o.Key 10.5 $Brush.Faint 'Consolas'; $k.Margin = '0,4,0,0'; $null = $left.Children.Add($k)
    }
    [Windows.Controls.Grid]::SetColumn($left, 0); $null = $g.Children.Add($left)

    $cur = Get-OptValue $o
    switch ($o.Kind) {
        { $_ -in 'toggle', 'file' } {
            $cb = New-Object Windows.Controls.CheckBox
            $cb.Style = $Win.Resources['Switch']; $cb.VerticalAlignment = 'Center'
            $cb.IsChecked = $(if ($o.Kind -eq 'file') { $cur -eq '1' } else { $cur -eq $o.On })
            $cb.Tag = $o
            $cb.Add_Click({
                $opt = $this.Tag
                try {
                    if ($opt.Kind -eq 'file') { Set-OptValue $opt $(if ($this.IsChecked) { '1' } else { '' }) }
                    else { Set-OptValue $opt $(if ($this.IsChecked) { $opt.On } else { $opt.Off }) }
                    Show-Saved $opt
                } catch { Show-Error $_ }
            })
            $control = $cb
        }
        'choice' {
            $box = New-Object Windows.Controls.ComboBox
            $box.VerticalAlignment = 'Center'
            $sel = -1; $i = 0
            foreach ($c in $o.Choices) {
                $item = New-Object Windows.Controls.ComboBoxItem
                $item.Content = $c[0]; $item.Tag = $c[1]
                $null = $box.Items.Add($item)
                if ($sel -lt 0 -and "$($c[1])" -eq "$cur") { $sel = $i }
                $i++
            }
            if ($sel -lt 0) {
                $item = New-Object Windows.Controls.ComboBoxItem
                $item.Content = $(if ($cur -eq '') { 'Not set' } else { "Custom ($cur)" }); $item.Tag = $cur
                $null = $box.Items.Add($item); $sel = $box.Items.Count - 1
            }
            $box.SelectedIndex = $sel
            $box.Tag = $o
            $box.Add_SelectionChanged({
                $opt = $this.Tag
                try { Set-OptValue $opt ([string]$this.SelectedItem.Tag); Show-Saved $opt } catch { Show-Error $_ }
            })
            $control = $box
        }
        'envmulti' {
            $box = New-Object Windows.Controls.ComboBox
            $box.VerticalAlignment = 'Center'
            $sel = -1; $i = 0
            foreach ($c in $o.Choices) {
                $item = New-Object Windows.Controls.ComboBoxItem
                $item.Content = $c[0]; $item.Tag = $c[1]
                $null = $box.Items.Add($item)
                $match = $true
                foreach ($k in $c[1].Keys) { if ((Get-Env $k) -ne $c[1][$k]) { $match = $false } }
                if ($sel -lt 0 -and $match) { $sel = $i }
                $i++
            }
            $box.SelectedIndex = $sel
            $box.Tag = $o
            $box.Add_SelectionChanged({
                $pairs = $this.SelectedItem.Tag
                try { foreach ($k in $pairs.Keys) { Set-Env $k $pairs[$k] }; Show-Saved $this.Tag } catch { Show-Error $_ }
            })
            $control = $box
        }
    }
    $control.IsEnabled = -not $script:Running
    [Windows.Controls.Grid]::SetColumn($control, 1); $null = $g.Children.Add($control)
    $card.Child = $g
    return $card
}

function Add-Heading([string]$Title, [string]$Sub) {
    $null = $ui.Page.Children.Add((New-Text $Title 30 $Brush.Ink 'Bahnschrift' 'SemiBold'))
    if ($Sub) { $s = New-Text $Sub 13 $Brush.Dim; $s.Margin = '0,4,0,18'; $null = $ui.Page.Children.Add($s) }
}
function Add-Group([string]$Name) {
    $t = New-Text ($Name.ToUpperInvariant()) 11.5 $Brush.Accent 'Bahnschrift' 'SemiBold'
    $t.Margin = '2,18,0,8'
    $null = $ui.Page.Children.Add($t)
}
function Add-Options([string]$Page) {
    $group = $null
    foreach ($o in ($Options | Where-Object Page -eq $Page)) {
        if ($o.Kind -eq 'file') {
            # A mod that is not there, on or off, has no switch.
            $f = Join-Path $Root $o.Key
            if (-not (Test-Path -LiteralPath $f) -and -not (Test-Path -LiteralPath "$f.off")) { continue }
        }
        if ($o.Group -ne $group) { Add-Group $o.Group; $group = $o.Group }
        $null = $ui.Page.Children.Add((New-OptionRow $o))
    }
}

$Pages = [ordered]@{
    Play        = @('Play', 'Start the game, pick the console and the basics.')
    Game        = @('In-Game Settings', 'The game''s own graphics settings: the F10 menu''s file. Changes in F10 show here too.')
    Graphics    = @('Graphics', 'Picture, upscaling and frame generation switches of larp.')
    Performance = @('Performance', "What makes frames faster or more even. The defaults are $Build's.")
    Stability   = @('Stability', 'Fixes against hangs, flicker and crashes, and the logs.')
    Controls    = @('Controls', 'Mouse, keyboard and pad.')
    Mods        = @('Mods', 'What larp loads from the mods folder.')
    Advanced    = @('Advanced', "Every LARP_ switch of bin\launch.ps1. Empty turns a switch off; Reset goes back to $Build's value.")
}

function Show-Page([string]$Name) {
    $script:CurrentPage = $Name
    $ui.Page.Children.Clear()
    $ui.Scroll.ScrollToTop()
    Add-Heading $Pages[$Name][0] $Pages[$Name][1]
    switch ($Name) {
        'Play'     { Add-PlayPage }
        'Advanced' { Add-AdvancedPage }
        default    {
            if ($Name -eq 'Game' -and -not (Test-Path -LiteralPath $GamePath)) {
                $null = $ui.Page.Children.Add((New-Text 'The game''s settings file is made at the first start. Play once, then come back here.' 13 $Brush.Dim))
            }
            Add-Options $Name
        }
    }
}

function Add-PlayPage {
    # The game's folder.
    Add-Group 'Game folder'
    $card = New-Object Windows.Controls.Border
    $card.CornerRadius = 10; $card.Padding = '18,12'; $card.Background = $Brush.Card; $card.Margin = '0,0,0,6'
    $g = New-Object Windows.Controls.Grid
    $g.ColumnDefinitions.Add((New-Object Windows.Controls.ColumnDefinition -Property @{ Width = '*' }))
    $g.ColumnDefinitions.Add((New-Object Windows.Controls.ColumnDefinition -Property @{ Width = 'Auto' }))
    $dir = if (Test-Path -LiteralPath $GameDirTxt) { (Get-Content -LiteralPath $GameDirTxt -TotalCount 1).Trim().Trim('"') } else { '' }
    $ok = $dir -and ((Test-Path -LiteralPath (Join-Path $dir 'game_scarlett_master.exe')) -or (Test-Path -LiteralPath (Join-Path $dir 'game.exe')))
    $sp = New-Object Windows.Controls.StackPanel
    $null = $sp.Children.Add((New-Text $(if ($dir) { $dir } else { 'Not set' }) 14 $Brush.Ink 'Segoe UI' 'SemiBold'))
    $null = $sp.Children.Add((New-Text $(if ($ok) { 'Game found' } else { 'No game_scarlett_master.exe there: pick the folder that has it.' }) 12 $(if ($ok) { $Brush.Dim } else { [Windows.Media.Brushes]::Orange })))
    $null = $g.Children.Add($sp)
    $b = New-Object Windows.Controls.Button
    $b.Style = $Win.Resources['Ghost']; $b.Content = 'Change'; $b.VerticalAlignment = 'Center'; $b.IsEnabled = -not $script:Running
    $b.Add_Click({
        $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
        $dlg.Description = 'The folder with game_scarlett_master.exe'
        if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
            $p = $dlg.SelectedPath
            if ((Test-Path -LiteralPath (Join-Path $p 'game_scarlett_master.exe')) -or (Test-Path -LiteralPath (Join-Path $p 'game.exe'))) {
                Write-Text $GameDirTxt "$p`r`n"; Show-Page 'Play'
            } else { Set-Status 'That folder has no game_scarlett_master.exe' 'Pick the folder the game''s exe is in.' }
        }
    })
    [Windows.Controls.Grid]::SetColumn($b, 1); $null = $g.Children.Add($b)
    $card.Child = $g
    $null = $ui.Page.Children.Add($card)
    Add-Options 'Play'

    # The sessions so far.
    $rows = @(Read-Sessions | Select-Object -Last 6)
    if ($rows.Count -gt 0) {
        Add-Group 'Recent sessions'
        [array]::Reverse($rows)
        foreach ($r in $rows) {
            $line = New-Object Windows.Controls.Grid
            $line.Margin = '18,4,18,4'
            foreach ($w in 170, 120, 170, 0) {
                $cd = New-Object Windows.Controls.ColumnDefinition
                $cd.Width = $(if ($w -eq 0) { [Windows.GridLength]::new(1, 'Star') } else { [Windows.GridLength]::new($w) })
                $line.ColumnDefinitions.Add($cd)
            }
            $ms = if ($r.median_ms) { [double]::Parse($r.median_ms, $Inv) } else { $null }
            $cells = @($r.date, (Format-Length ([int]$r.seconds)),
                $(if ($ms) { ('{0:0.0} ms' -f $ms) + $Dot + ('{0:0} fps' -f (1000 / $ms)) } else { 'no frames in the world' }),
                $(if ([int]$r.world_minutes -gt 0) { "$($r.world_minutes) min in the world" } else { '' }))
            for ($i = 0; $i -lt 4; $i++) {
                $t = New-Text $cells[$i] 12.5 $(if ($i -eq 0) { $Brush.Dim } else { $Brush.Ink })
                [Windows.Controls.Grid]::SetColumn($t, $i); $null = $line.Children.Add($t)
            }
            $null = $ui.Page.Children.Add($line)
        }
    }
}

function Add-AdvancedPage {
    $names = @($Switches.Keys) + @($Overrides.Keys | Where-Object { -not $Switches.Contains($_) })
    $names = $names | Sort-Object -Unique
    foreach ($name in $names) {
        $def = if ($Switches.Contains($name)) { $Switches[$name].Default } else { '' }
        $note = if ($Switches.Contains($name)) { $Switches[$name].Note } else { 'Added here.' }
        $card = New-Object Windows.Controls.Border
        $card.CornerRadius = 10; $card.Padding = '16,9'; $card.Margin = '0,0,0,5'; $card.Background = $Brush.Card
        $g = New-Object Windows.Controls.Grid
        foreach ($w in '*', 'Auto', 'Auto') { $g.ColumnDefinitions.Add((New-Object Windows.Controls.ColumnDefinition -Property @{ Width = $w })) }
        $sp = New-Object Windows.Controls.StackPanel; $sp.Margin = '0,0,16,0'; $sp.VerticalAlignment = 'Center'
        $changed = $Overrides.Contains($name)
        $null = $sp.Children.Add((New-Text $name 12.5 $(if ($changed) { $Brush.Accent } else { $Brush.Ink }) 'Consolas' 'SemiBold'))
        $sub = "${Build}: $(if ($def -eq '') { 'off' } else { $def })"
        if ($note) { $sub += $Dot + $note }
        $d = New-Text $sub 11.5 $Brush.Dim; $d.Margin = '0,2,0,0'; $null = $sp.Children.Add($d)
        $null = $g.Children.Add($sp)
        $tb = New-Object Windows.Controls.TextBox
        $tb.Width = 150; $tb.VerticalAlignment = 'Center'; $tb.Text = (Get-Env $name); $tb.Tag = $name; $tb.IsEnabled = -not $script:Running
        $tb.FontFamily = 'Consolas'
        $tb.Add_LostFocus({ try { if ($this.Text.Trim() -ne (Get-Env $this.Tag)) { Set-Env $this.Tag $this.Text.Trim(); Show-Saved $null } } catch { Show-Error $_ } })
        $tb.Add_KeyDown({ if ($_.Key -eq 'Return') { [Windows.Input.Keyboard]::ClearFocus() } })
        [Windows.Controls.Grid]::SetColumn($tb, 1); $null = $g.Children.Add($tb)
        $rb = New-Object Windows.Controls.Button
        $rb.Style = $Win.Resources['Ghost']; $rb.Content = 'Reset'; $rb.Margin = '8,0,0,0'; $rb.Tag = $name
        $rb.IsEnabled = $changed -and -not $script:Running
        $rb.Add_Click({ $Overrides.Remove($this.Tag); Save-Overrides; Show-Page 'Advanced'; Show-Saved $null })
        [Windows.Controls.Grid]::SetColumn($rb, 2); $null = $g.Children.Add($rb)
        $card.Child = $g
        $null = $ui.Page.Children.Add($card)
    }
    $reset = New-Object Windows.Controls.Button
    $reset.Style = $Win.Resources['Ghost']; $reset.Content = "Reset every switch to $Build"; $reset.HorizontalAlignment = 'Left'; $reset.Margin = '0,14,0,0'
    $reset.IsEnabled = ($Overrides.Count -gt 0) -and -not $script:Running
    $reset.Add_Click({ $Overrides.Clear(); Save-Overrides; Show-Page 'Advanced'; Show-Saved $null })
    $null = $ui.Page.Children.Add($reset)
}

function Set-Status([string]$Main, [string]$Sub) { $ui.StatusText.Text = $Main; $ui.StatusSub.Text = $Sub }
function Show-Saved($o) {
    $what = if ($o) { $o.Label } else { 'Switch' }
    $when = 'at the next start'
    if ($o -and $o.Store -eq 'game') { $when = 'at the next start (F10 changes it while you play)' }
    Set-Status 'Saved' ($what + $Dot + "takes effect $when")
}
function Show-Error($e) { Set-Status 'Could not save' "$($e.Exception.Message)" }

function Show-Report($r) {
    if (-not $r) { return }
    $ui.RepLength.Text = Format-Length $r.Seconds
    if ($r.MedianMs) {
        $ui.RepMs.Text = '{0:0.0} ms' -f $r.MedianMs
        $ui.RepFps.Text = '{0:0} FPS' -f (1000 / $r.MedianMs)
    } else { $ui.RepMs.Text = '-'; $ui.RepFps.Text = '' }
    $ui.Report.ToolTip = "Session $($r.When.ToString('yyyy-MM-dd HH:mm')): $(Format-Length $r.Seconds) from start to exit, $($r.WorldMinutes) minutes in the world.`nMedian frame: the median time between frames shown while in the world (logs\play.log)."
}

# The navigation.
foreach ($k in $Pages.Keys) {
    $rb = New-Object Windows.Controls.RadioButton
    $rb.Style = $Win.Resources['Nav']; $rb.GroupName = 'nav'; $rb.Content = $Pages[$k][0].ToUpperInvariant(); $rb.Tag = $k
    $rb.Add_Checked({ Show-Page $this.Tag })
    $null = $ui.Nav.Children.Add($rb)
}

# ------------------------------------------------------------------------------------------------
# Playing
# ------------------------------------------------------------------------------------------------
$Proc = $null
$Started = $null
$Minimized = $false
$Timer = New-Object Windows.Threading.DispatcherTimer
$Timer.Interval = [TimeSpan]::FromSeconds(1)

function Set-Running([bool]$On) {
    $script:Running = $On
    $ui.PlayBtn.IsEnabled = -not $On
    $ui.PlayText.Text = $(if ($On) { 'RUNNING' } else { 'PLAY' })
    Show-Page $script:CurrentPage
}

$ui.PlayBtn.Add_Click({
    if ($script:Running) { return }
    if (-not (Test-Path -LiteralPath $GameDirTxt)) { Set-Status 'Pick the game folder first' ('Play' + $Dot + 'Game folder'); return }
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$LaunchPs`"")
    if ($State.console -eq 's') { $a += '-SeriesS' }
    if ($State.intro -eq '1') { $a += '-Intro' }
    if ($State.prewarm -ne '1') { $a += '-NoPrewarm' }
    New-Item -ItemType Directory -Force $LogDir | Out-Null
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $env:ComSpec
    $psi.Arguments = "/d /c `"powershell.exe $($a -join ' ') > `"$RunLog`" 2>&1`""
    $psi.WorkingDirectory = $Root
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $script:Started = Get-Date
    $script:Proc = [Diagnostics.Process]::Start($psi)
    Set-Running $true
    Set-Status $(if ($State.prewarm -eq '1') { 'Checking shaders' } else { 'Starting' }) 'The game window opens when it is ready.'
    $Timer.Start()
})

$Timer.Add_Tick({
    $p = $script:Proc
    if (-not $p) { $Timer.Stop(); return }
    $inGame = (Test-Path -LiteralPath $PlayLog) -and (Get-Item -LiteralPath $PlayLog).LastWriteTime -ge $script:Started
    if (-not $p.HasExited) {
        $mins = [int][math]::Floor(((Get-Date) - $script:Started).TotalMinutes)
        if ($inGame) {
            Set-Status 'In game' ("Playing for $mins min" + $Dot + 'close the game to see the session report')
            if (-not $script:Minimized) { $script:Minimized = $true; $Win.WindowState = 'Minimized' }
        } else { Set-Status 'Checking shaders' 'Preparing shaders and pipelines (fast when the cache is warm).' }
        return
    }
    $Timer.Stop()
    $script:Minimized = $false
    $code = $p.ExitCode
    $script:Proc = $null
    Set-Running $false
    $Win.WindowState = 'Normal'; $null = $Win.Activate()
    if ($inGame) {
        $r = Measure-Session $PlayLog
        if ($r) {
            Add-Session $r $code
            Show-Report $r
            $med = if ($r.MedianMs) { ('{0:0.0} ms median' -f $r.MedianMs) + (' ({0:0} fps)' -f (1000 / $r.MedianMs)) } else { 'no frames in the world' }
            Set-Status 'Session ended' ((Format-Length $r.Seconds) + $Dot + $med + $Dot + "$($r.WorldMinutes) min in the world")
            if ($script:CurrentPage -eq 'Play') { Show-Page 'Play' }
            return
        }
    }
    $tail = if (Test-Path -LiteralPath $RunLog) { (Get-Content -LiteralPath $RunLog -Tail 3) -join '  ' } else { '' }
    Set-Status "The game did not start (exit $code)" $(if ($tail) { $tail } else { 'See logs\launcher-run.log' })
})

# ------------------------------------------------------------------------------------------------
# Start
# ------------------------------------------------------------------------------------------------
$hooked = (Test-Path -LiteralPath $LaunchPs) -and ((Get-Content -LiteralPath $LaunchPs -Raw) -match 'overrides\.ini')
if ($hooked) { Set-Status 'Ready' ("$($Overrides.Count) switch(es) changed from $Build" + $Dot + 'options are saved as you change them') }
else { Set-Status 'bin\launch.ps1 does not read bin\overrides.ini' 'Switches set here have no effect until it does.' }

$last = @(Read-Sessions | Select-Object -Last 1)
if ($last.Count -gt 0 -and $last[0].log_start) {
    $l = $last[0]
    Show-Report ([pscustomobject]@{ When = [datetime]::Parse($l.log_start, $Inv); Seconds = [int]$l.seconds
        MedianMs = $(if ($l.median_ms) { [double]::Parse($l.median_ms, $Inv) } else { $null }); WorldMinutes = [int]$l.world_minutes })
} elseif (Test-Path -LiteralPath $PlayLog) {
    # No session yet: the last play.log, once.
    $r = Measure-Session $PlayLog
    if ($r) { Add-Session $r ''; Show-Report $r }
}

$startPage = if ($Shot) { $ShotPage } else { 'Play' }
foreach ($rb in $ui.Nav.Children) { if ($rb.Tag -eq $startPage) { $rb.IsChecked = $true } }

if ($Shot) {
    # A picture of the window, for checking the look.
    $Win.Add_ContentRendered({
        $Win.Dispatcher.Invoke([Action]{}, 'Background')
        $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]$Win.ActualWidth), ([int]$Win.ActualHeight), 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
        $bmp.Render($Win.Content)
        $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
        $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
        $fs = [IO.File]::Create($Shot); $enc.Save($fs); $fs.Close()
        $Win.Close()
    })
}
$null = $Win.ShowDialog()
