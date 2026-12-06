# GARUDA G5 SITL Simulation Launcher (Home: 13.03297 N, 77.59218 E)
Write-Host "=== GARUDA G5 VTOL SITL Simulation ===" -ForegroundColor Cyan
Write-Host "1. Open Mission Planner -> Simulation tab -> Select 'Plane' (QuadPlane) and click 'QuadPlane' / 'Tiltrotor'" -ForegroundColor Yellow
Write-Host "   Default Home is pre-configured to: 13.03297 N, 77.59218 E" -ForegroundColor Green
Write-Host "2. Once SITL is running and connected on UDP 14550, starting GARUDA G5 Autonomous Flyer (with simulated obstacle avoidance)..." -ForegroundColor Yellow

python "$PSScriptRoot\garuda_vtol_flyer.py" --sitl --simulate-obstacle --dest-lat 13.03550 --dest-lon 77.59500 --alt 30
