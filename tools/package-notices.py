"""Bundle the license files supplied by the selected runtime and NuGet packages."""
import json
from pathlib import Path
import shutil
import sys


def copy_notices(assets: Path, destination: Path, rid: str) -> None:
    data = json.loads(assets.read_text(encoding="utf-8-sig"))
    roots = [Path(folder) for folder in data["packageFolders"]]
    selected = {}
    for package, details in data["libraries"].items():
        if details["type"] != "package":
            continue
        name, version = package.lower().split("/")
        if "webassembly" in name or "buildservices" in name or "illink.tasks" in name:
            continue
        if ".nativeassets." in name and not name.endswith(".win32" if rid == "win-x64" else ".linux"):
            continue
        if rid != "win-x64" and ".windows." in name:
            continue
        selected[name] = version

    runtime = "microsoft.netcore.app.runtime." + rid
    for target in data["project"]["frameworks"].values():
        for dep in target.get("downloadDependencies", []):
            if dep["name"].lower() == runtime:
                selected[runtime] = dep["version"].strip("[]").split(",")[0]

    for name, version in sorted(selected.items()):
        for root in roots:
            package = root / name / version
            if not package.is_dir():
                continue
            for source in package.iterdir():
                if not source.is_file() or source.name.lower() not in {
                    "license", "license.txt", "license.md", "third-party-notices.txt",
                    "thirdpartynotices.txt", "copying", "notice", "notice.txt",
                }:
                    continue
                folder = destination / "licenses" / name
                folder.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, folder / source.name)
            break


if __name__ == "__main__":
    copy_notices(Path("Holm.App/obj/project.assets.json"), Path(sys.argv[1]), sys.argv[2])
