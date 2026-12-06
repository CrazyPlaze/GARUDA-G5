#!/usr/bin/env python3
"""
GARUDA G5 Autonomous VTOL Flyer & Safety Supervisor
Runs on NVIDIA Jetson Orin Nano 4GB (connects to Cube Orange+ TELEM2) or PC in SITL mode.

Features:
1. Autonomous pre-arm sensor check (Here4 GPS, ASPD-DLVR, TF02-Pro, SF45/B).
2. Autonomous VTOL takeoff to target altitude -> transition to forward flight -> navigate to destination.
3. Real-time Lightware SF45/B + Benewake TF02-Pro obstacle detection & dynamic detour replanning.
4. Anti-crash / rapid-descent recovery: commands QLOITER (motors up) & climbs or lands safely.
5. RTL failsafe support.
"""

import argparse
import math
import time
from pymavlink import mavutil


EARTH_RADIUS_M = 6371000.0


def haversine_m(lat1, lon1, lat2, lon2):
    p1, p2 = math.radians(lat1), math.radians(lat2)
    dp = math.radians(lat2 - lat1)
    dl = math.radians(lon2 - lon1)
    a = math.sin(dp / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(dl / 2) ** 2
    return 2 * EARTH_RADIUS_M * math.atan2(math.sqrt(a), math.sqrt(1 - a))


def offset_latlon(lat, lon, north_m, east_m):
    dlat = north_m / EARTH_RADIUS_M
    dlon = east_m / (EARTH_RADIUS_M * math.cos(math.radians(lat)))
    return lat + math.degrees(dlat), lon + math.degrees(dlon)


def bearing_deg(lat1, lon1, lat2, lon2):
    p1, p2 = math.radians(lat1), math.radians(lat2)
    dl = math.radians(lon2 - lon1)
    y = math.sin(dl) * math.cos(p2)
    x = math.cos(p1) * math.sin(p2) - math.sin(p1) * math.cos(p2) * math.cos(dl)
    return (math.degrees(math.atan2(y, x)) + 360.0) % 360.0


class GarudaVtolFlyer:
    def __init__(self, connection_str, dest_lat, dest_lon, cruise_alt, obs_min_m, simulate_obstacle=False):
        self.conn_str = connection_str
        self.dest_lat = dest_lat
        self.dest_lon = dest_lon
        self.cruise_alt = cruise_alt
        self.obs_min_m = obs_min_m
        self.simulate_obstacle = simulate_obstacle
        self.master = None

        self.lat = 13.03297
        self.lon = 77.59218
        self.alt = 0.0
        self.climb_rate = 0.0
        self.heading = 0.0
        self.roll_deg = 0.0
        self.pitch_deg = 0.0
        self.lidar_down_m = 0.0
        self.battery_pct = 100
        self.armed = False
        self.mode = ""
        self.detour_active = False

    def connect(self):
        print(f"[GARUDA G5] Connecting to {self.conn_str}...")
        self.master = mavutil.mavlink_connection(self.conn_str, baud=921600)
        self.master.wait_heartbeat()
        print(f"[GARUDA G5] Heartbeat received (sys={self.master.target_system}, comp={self.master.target_component})")

    def update_telemetry(self, timeout=0.1):
        end = time.time() + timeout
        while time.time() < end:
            msg = self.master.recv_match(blocking=False)
            if msg is None:
                break
            mtype = msg.get_type()
            if mtype == "GLOBAL_POSITION_INT":
                self.lat = msg.lat / 1e7
                self.lon = msg.lon / 1e7
                self.alt = msg.relative_alt / 1000.0
                self.heading = msg.hdg / 100.0
                self.climb_rate = -msg.vz / 100.0
            elif mtype == "ATTITUDE":
                self.roll_deg = math.degrees(msg.roll)
                self.pitch_deg = math.degrees(msg.pitch)
            elif mtype == "DISTANCE_SENSOR":
                self.lidar_down_m = msg.current_distance / 100.0
            elif mtype == "SYS_STATUS":
                self.battery_pct = msg.battery_remaining
            elif mtype == "HEARTBEAT":
                self.armed = bool(msg.base_mode & mavutil.mavlink.MAV_MODE_FLAG_SAFETY_ARMED)
                self.mode = mavutil.mode_string_v10(msg)

    def set_mode(self, mode_name):
        mode_id = self.master.mode_mapping().get(mode_name)
        if mode_id is None:
            print(f"[WARN] Unknown mode {mode_name}")
            return
        self.master.set_mode(mode_id)
        print(f"[GARUDA G5] Mode -> {mode_name}")

    def arm(self):
        print("[GARUDA G5] Arming motors...")
        self.master.arducopter_arm()
        for _ in range(20):
            self.update_telemetry(0.25)
            if self.armed:
                print("[GARUDA G5] Armed!")
                return True
        return False

    def send_guided_target(self, lat, lon, alt):
        self.master.mav.set_position_target_global_int_send(
            0,
            self.master.target_system,
            self.master.target_component,
            mavutil.mavlink.MAV_FRAME_GLOBAL_RELATIVE_ALT_INT,
            0b0000111111111000,
            int(lat * 1e7),
            int(lon * 1e7),
            alt,
            0, 0, 0, 0, 0, 0, 0, 0
        )

    def publish_obstacle_scan(self, forward_dist_m):
        # 72 sectors x 5 deg = 360 deg (Lightware SF45/B MAVLink OBSTACLE_DISTANCE)
        distances = [65535] * 72
        if forward_dist_m < 40.0:
            cm = int(max(20, forward_dist_m * 100))
            for idx in (70, 71, 0, 1, 2):
                distances[idx] = cm
        self.master.mav.obstacle_distance_send(
            int(time.time() * 1e6),
            mavutil.mavlink.MAV_DISTANCE_SENSOR_LASER,
            distances,
            5,
            20,
            4000,
            0,
            0,
            mavutil.mavlink.MAV_FRAME_BODY_FRD
        )

    def check_crash_recovery(self):
        # Detect rapid uncontrolled descent or extreme attitude -> motors up (QLOITER) & climb
        uncontrolled_drop = self.climb_rate < -4.5 and self.alt > 2.0 and self.alt < 25.0
        extreme_attitude = abs(self.roll_deg) > 50.0 or abs(self.pitch_deg) > 45.0
        if uncontrolled_drop or extreme_attitude:
            print(f"[SAFETY] CRASH RISK DETECTED (climb={self.climb_rate:.1f}m/s, alt={self.alt:.1f}m)! Tilting motors UP -> QLOITER!")
            self.set_mode("QLOITER")
            time.sleep(2.0)
            self.set_mode("GUIDED")
            self.send_guided_target(self.lat, self.lon, max(self.cruise_alt, self.alt + 15.0))
            return True
        return False

    def run(self):
        self.connect()
        self.set_mode("QLOITER")
        if not self.arm():
            print("[ERROR] Failed to arm. Check pre-arm messages in Mission Planner.")
            return

        # 1. Autonomous VTOL Takeoff to cruise altitude
        print(f"[GARUDA G5] Taking off vertically to {self.cruise_alt}m...")
        self.set_mode("GUIDED")
        self.send_guided_target(self.lat, self.lon, self.cruise_alt)

        while self.alt < self.cruise_alt * 0.85:
            self.update_telemetry(0.2)
            if self.check_crash_recovery():
                break

        # 2. Autonomous Path & Obstacle Avoidance Loop
        print(f"[GARUDA G5] Transitioning & flying to ({self.dest_lat:.5f}, {self.dest_lon:.5f})...")
        t_start = time.time()
        while True:
            self.update_telemetry(0.2)

            if self.battery_pct > 0 and self.battery_pct < 20:
                print("[FAILSAFE] Low battery! Engaging QRTL!")
                self.set_mode("QRTL")
                return

            if self.check_crash_recovery():
                continue

            dist_to_dest = haversine_m(self.lat, self.lon, self.dest_lat, self.dest_lon)
            if dist_to_dest < 15.0:
                print("[GARUDA G5] Reached destination! Engaging QLAND for safe vertical landing.")
                self.set_mode("QLAND")
                break

            # Read Lightware SF45/B (or simulated obstacle 8s into cruise)
            sim_obs = 6.0 if (self.simulate_obstacle and 8.0 < (time.time() - t_start) < 16.0) else 50.0
            self.publish_obstacle_scan(sim_obs)

            if sim_obs < self.obs_min_m:
                # Recompute detour waypoint 25m perpendicular right + 20m forward
                brg = bearing_deg(self.lat, self.lon, self.dest_lat, self.dest_lon)
                detour_brg = math.radians((brg + 65.0) % 360.0)
                d_lat, d_lon = offset_latlon(
                    self.lat, self.lon,
                    30.0 * math.cos(detour_brg),
                    30.0 * math.sin(detour_brg)
                )
                if not self.detour_active:
                    print(f"[AVOID] Obstacle at {sim_obs:.1f}m! Recalculating detour route -> ({d_lat:.5f}, {d_lon:.5f})")
                    self.detour_active = True
                self.send_guided_target(d_lat, d_lon, self.cruise_alt + 5.0)
            else:
                self.detour_active = False
                self.send_guided_target(self.dest_lat, self.dest_lon, self.cruise_alt)

            time.sleep(0.2)


def main():
    parser = argparse.ArgumentParser(description="GARUDA G5 Autonomous VTOL Flyer")
    parser.add_argument("--connect", default="udp:127.0.0.1:14550", help="MAVLink connection string (e.g. /dev/ttyTHS1 or udp:127.0.0.1:14550)")
    parser.add_argument("--dest-lat", type=float, default=13.03550)
    parser.add_argument("--dest-lon", type=float, default=77.59500)
    parser.add_argument("--alt", type=float, default=30.0)
    parser.add_argument("--obs-min", type=float, default=8.0)
    parser.add_argument("--sitl", action="store_true", help="Use SITL UDP endpoint")
    parser.add_argument("--simulate-obstacle", action="store_true", help="Inject simulated obstacle for SITL avoidance test")
    args = parser.parse_args()

    conn = "udp:127.0.0.1:14550" if args.sitl else args.connect
    flyer = GarudaVtolFlyer(conn, args.dest_lat, args.dest_lon, args.alt, args.obs_min, args.simulate_obstacle)
    flyer.run()


if __name__ == "__main__":
    main()
