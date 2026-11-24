param([string]$Name='final',[switch]$BossUnlocks,[switch]$ArmoryInteraction,[switch]$LivingArmament)
# 保留既有UI入口；隔离包准备、互斥回放和正常退出统一由菜单回放启动器管理。
& "$PSScriptRoot/run_menu_render.ps1" -Kind Information -Name $Name -BossUnlocks:$BossUnlocks -ArmoryInteraction:$ArmoryInteraction -LivingArmament:$LivingArmament
