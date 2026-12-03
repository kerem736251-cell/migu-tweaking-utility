# Migu tweak engine: reads, writes and restores registry values, services and scheduled tasks.
# Every write function returns the previous state so it can be restored exactly.

function Get-RegState([string]$Path, [string]$Name) {
  $k = "Registry::$Path"
  try { $item = Get-Item -LiteralPath $k -ErrorAction Stop } catch { return @{ exists = $false } }
  if (-not ($item.GetValueNames() -contains $Name)) { return @{ exists = $false } }
  $kind = $item.GetValueKind($Name).ToString()
  $v = $item.GetValue($Name, $null, 'DoNotExpandEnvironmentNames')
  if ($v -is [byte[]]) { $v = [int[]]$v }
  elseif ($kind -eq 'DWord') { $v = [uint32]([BitConverter]::ToUInt32([BitConverter]::GetBytes([int32]$v), 0)) }
  return @{ exists = $true; type = $kind; value = $v }
}

function Convert-RegValue([string]$Type, $Value) {
  switch ($Type) {
    'DWord' { return [BitConverter]::ToInt32([BitConverter]::GetBytes([uint32]([double]$Value)), 0) }
    'QWord' { return [int64]$Value }
    'Binary' { return [byte[]]@($Value) }
    'MultiString' { return [string[]]@($Value) }
    default { return [string]$Value }
  }
}

function Set-RegState([string]$Path, [string]$Name, [string]$Type, $Value) {
  $k = "Registry::$Path"
  if (-not (Test-Path -LiteralPath $k)) { New-Item -Path $k -Force | Out-Null }
  New-ItemProperty -LiteralPath $k -Name $Name -PropertyType $Type -Value (Convert-RegValue $Type $Value) -Force | Out-Null
}

function Remove-RegState([string]$Path, [string]$Name) {
  $k = "Registry::$Path"
  if (Test-Path -LiteralPath $k) { Remove-ItemProperty -LiteralPath $k -Name $Name -ErrorAction SilentlyContinue }
}

function Test-RegEqual($State, [string]$Type, $Value) {
  if (-not $State.exists) { return $false }
  if ($Type -eq 'Binary' -or $Type -eq 'MultiString') { return ((@($State.value) -join ',') -eq (@($Value) -join ',')) }
  if ($Type -eq 'DWord' -or $Type -eq 'QWord') { try { return ([double]$State.value -eq [double]$Value) } catch { return $false } }
  return ([string]$State.value -eq [string]$Value)
}

function Get-SvcState([string]$Name) {
  $s = Get-Service -Name $Name -ErrorAction SilentlyContinue
  if (-not $s) { return @{ exists = $false } }
  $st = $s.StartType.ToString()
  if ($st -eq 'Automatic') {
    $d = (Get-ItemProperty -LiteralPath "HKLM:\SYSTEM\CurrentControlSet\Services\$Name" -Name DelayedAutostart -ErrorAction SilentlyContinue).DelayedAutostart
    if ($d -eq 1) { $st = 'AutomaticDelayed' }
  }
  return @{ exists = $true; startup = $st; status = $s.Status.ToString() }
}

function Set-SvcState([string]$Name, [string]$Startup, [bool]$Stop) {
  $map = @{ Disabled = 'disabled'; Manual = 'demand'; Automatic = 'auto'; AutomaticDelayed = 'delayed-auto' }
  $o = & sc.exe config $Name start= $map[$Startup] 2>&1
  if ($LASTEXITCODE -ne 0) { throw "sc.exe config $Name failed: $($o -join ' ')" }
  if ($Stop -and $Startup -eq 'Disabled') { Stop-Service -Name $Name -Force -ErrorAction SilentlyContinue }
}

function Get-TaskState([string]$TaskPath, [string]$TaskName) {
  $t = Get-ScheduledTask -TaskPath $TaskPath -TaskName $TaskName -ErrorAction SilentlyContinue
  if (-not $t) { return @{ exists = $false } }
  return @{ exists = $true; enabled = ($t.State.ToString() -ne 'Disabled') }
}

function Set-TaskState([string]$TaskPath, [string]$TaskName, [bool]$Enabled) {
  if ($Enabled) { Enable-ScheduledTask -TaskPath $TaskPath -TaskName $TaskName | Out-Null }
  else { Disable-ScheduledTask -TaskPath $TaskPath -TaskName $TaskName | Out-Null }
}

# Returns @{ state = 'applied'|'not_applied'|'na'; current = ... }
function Test-Action($a) {
  switch ($a.type) {
    'reg' {
      $s = Get-RegState $a.path $a.name
      if ($a.delete) { return @{ state = $(if ($s.exists) { 'not_applied' } else { 'applied' }) } }
      return @{ state = $(if (Test-RegEqual $s $a.valueType $a.value) { 'applied' } else { 'not_applied' }) }
    }
    'service' {
      $s = Get-SvcState $a.name
      if (-not $s.exists) { return @{ state = 'na' } }
      return @{ state = $(if ($s.startup -eq $a.startup) { 'applied' } else { 'not_applied' }) }
    }
    'task' {
      $s = Get-TaskState $a.taskPath $a.taskName
      if (-not $s.exists) { return @{ state = 'na' } }
      return @{ state = $(if ($s.enabled -eq [bool]$a.enabled) { 'applied' } else { 'not_applied' }) }
    }
    'ps' {
      $r = & ([scriptblock]::Create($a.detect))
      return @{ state = $(if ($r -eq $true) { 'applied' } else { 'not_applied' }) }
    }
  }
  return @{ state = 'na' }
}

# Applies an action and returns the state it replaced.
function Invoke-Action($a) {
  switch ($a.type) {
    'reg' {
      $prev = Get-RegState $a.path $a.name
      if ($a.delete) { Remove-RegState $a.path $a.name } else { Set-RegState $a.path $a.name $a.valueType $a.value }
      return $prev
    }
    'service' {
      $prev = Get-SvcState $a.name
      if (-not $prev.exists) { return $prev }
      Set-SvcState $a.name $a.startup ([bool]$a.stop)
      return $prev
    }
    'task' {
      $prev = Get-TaskState $a.taskPath $a.taskName
      if (-not $prev.exists) { return $prev }
      Set-TaskState $a.taskPath $a.taskName ([bool]$a.enabled)
      return $prev
    }
    'ps' { & ([scriptblock]::Create($a.apply)) | Out-Null; return @{ exists = $true } }
  }
  throw "Unknown action type $($a.type)"
}

# Restores an action from its backup ($prev) or, without a backup, from its revertTo default.
function Restore-Action($a, $prev) {
  switch ($a.type) {
    'reg' {
      if ($null -ne $prev) {
        if ($prev.exists) { Set-RegState $a.path $a.name $prev.type $prev.value } else { Remove-RegState $a.path $a.name }
      } elseif ($null -ne $a.revertTo) {
        if ($a.revertTo.delete) { Remove-RegState $a.path $a.name } else { Set-RegState $a.path $a.name $a.valueType $a.revertTo.value }
      } else { Remove-RegState $a.path $a.name }
    }
    'service' {
      $target = $(if ($null -ne $prev -and $prev.exists) { $prev.startup } else { $a.revertTo })
      if (-not $target) { $target = 'Manual' }
      if ((Get-SvcState $a.name).exists) {
        Set-SvcState $a.name $target $false
        if ($null -ne $prev -and $prev.status -eq 'Running') { Start-Service -Name $a.name -ErrorAction SilentlyContinue }
      }
    }
    'task' {
      $en = $(if ($null -ne $prev -and $prev.exists) { [bool]$prev.enabled } else { -not [bool]$a.enabled })
      if ((Get-TaskState $a.taskPath $a.taskName).exists) { Set-TaskState $a.taskPath $a.taskName $en }
    }
    'ps' { & ([scriptblock]::Create($a.revert)) | Out-Null }
  }
}
