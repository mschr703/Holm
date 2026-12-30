"""Check the packaged status line with synthetic data in a temporary profile."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time


def check(binary: Path) -> None:
    with tempfile.TemporaryDirectory() as work:
        data = Path(work) / "data"
        data.mkdir()
        config = data / "settings.json"
        cache = data / "claude-usage.json"
        env = dict(os.environ, HOLM_SELFTEST=work)
        status = {
            "workspace": {"current_dir": "example-path"},
            "session_id": "example-id",
            "rate_limits": {
                "five_hour": {"used_percentage": 35, "resets_at": int(time.time()) + 600},
                "seven_day": {"used_percentage": 83, "resets_at": int(time.time()) + 86400},
            },
        }

        def run(enabled: bool) -> str:
            config.write_text(json.dumps({"ClaudeUsage": enabled}), encoding="utf-8")
            result = subprocess.run(
                [str(binary), "--claude-statusline"], env=env, input=json.dumps(status),
                text=True, capture_output=True, timeout=30, check=True,
            )
            return result.stdout.strip()

        assert run(False) == ""
        assert not cache.exists()
        assert run(True) == "5h 35%  7d 83%"
        payload = cache.read_text(encoding="utf-8")
        assert "example-" not in payload
        limits = json.loads(payload)["Limits"]
        assert [window["UsedPercent"] for window in limits] == [35, 83]
        assert [window["WindowMinutes"] for window in limits] == [300, 10080]
        assert not (data / "instance.lock").exists()
        print("Claude Code status line passed")


if __name__ == "__main__":
    folder = Path(sys.argv[1]).resolve()
    pattern = "Holm-*.exe" if os.name == "nt" else "Holm-*-linux-x64"
    executable, = folder.glob(pattern)
    check(executable)
