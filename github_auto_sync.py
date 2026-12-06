import subprocess
import time
import threading
from pathlib import Path
from watchdog.observers import Observer
from watchdog.events import FileSystemEventHandler

SOURCE = Path(r"V:\_VYOM UAV\_NEW MAIN\_MissionPlanner-master\MissionPlanner-master")
REPO = Path(r"V:\GARUDA-G5")
DESTINATION = REPO / "MissionPlanner-master"

timer = None
lock = threading.Lock()

def sync():
    with lock:
        try:
            print("\nSynchronizing files...", flush=True)

            result = subprocess.run([
                "robocopy", str(SOURCE), str(DESTINATION),
                "/MIR", "/XD", str(SOURCE / ".git"),
                "/R:2", "/W:2"
            ])

            if result.returncode >= 8:
                raise RuntimeError("File copy failed")

            subprocess.run(
                ["git", "add", "-A", "--", "MissionPlanner-master"],
                cwd=REPO, check=True
            )

            check = subprocess.run(
                ["git", "diff", "--cached", "--quiet"],
                cwd=REPO
            )

            if check.returncode == 0:
                print("No new changes.", flush=True)
                return

            if check.returncode != 1:
                raise RuntimeError("Git status check failed")

            subprocess.run(
                ["git", "commit", "-m", "Automatic MissionPlanner update"],
                cwd=REPO, check=True
            )

            subprocess.run(
                ["git", "push", "origin", "main"],
                cwd=REPO, check=True
            )

            print("SUCCESS: GitHub updated!", flush=True)

        except Exception as e:
            print("SYNC ERROR:", e, flush=True)

def schedule():
    global timer
    if timer:
        timer.cancel()
    timer = threading.Timer(5, sync)
    timer.start()

class Handler(FileSystemEventHandler):
    def on_any_event(self, event):
        if event.event_type in ("modified", "created", "deleted", "moved"):
            schedule()

if __name__ == "__main__":
    if not (REPO / ".git").exists():
        raise RuntimeError("GARUDA-G5 is not a Git repository")

    if not SOURCE.is_dir():
        raise RuntimeError("Source folder not found")

    DESTINATION.mkdir(exist_ok=True)

    print("Starting initial synchronization...", flush=True)
    sync()

    observer = Observer()
    observer.schedule(Handler(), str(SOURCE), recursive=True)
    observer.start()

    print("\nGARUDA-G5 AUTO SYNC RUNNING", flush=True)
    print("Watching:", SOURCE, flush=True)
    print("Press CTRL+C to stop.", flush=True)

    try:
        while True:
            time.sleep(1)
    except KeyboardInterrupt:
        observer.stop()
        if timer:
            timer.cancel()
    observer.join()
