"""Check the production service dependency boundary without building or running hosts."""

from __future__ import annotations

import argparse
import json
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PURE_PROJECTS = {
    "Impact.Service.Contracts": set(),
    "Impact.World.Operations": {"Impact.Service.Contracts"},
    "Impact.Persistence.Contracts": {"Impact.Service.Contracts"},
    "Impact.Service.Transport": {"Impact.Service.Contracts", "Impact.Persistence.Contracts"},
    "Impact.Client.Protocol": set(),
    "Impact.Service.Hosting": {"Impact.Service.Contracts", "Impact.Service.Transport"},
    "Impact.Gateway": {
        "Impact.Service.Hosting",
        "Impact.Service.Transport",
        "Impact.Service.Contracts",
        "Impact.Persistence.Contracts",
        "Impact.Client.Protocol",
    },
    "Impact.Login": {
        "Impact.Service.Hosting",
        "Impact.Service.Transport",
        "Impact.Service.Contracts",
        "Impact.Persistence.Contracts",
        "Impact.Client.Protocol",
    },
    "Impact.Game.Runtime": {"Impact.Service.Contracts"},
    "Impact.GatewayHost": {"Impact.Service.Hosting", "Impact.Gateway"},
    "Impact.LoginHost": {"Impact.Service.Hosting", "Impact.Login"},
    "Impact.GameHost": {"Impact.Service.Hosting", "Impact.Game"},
    "Impact.MapHost": {"Impact.Service.Hosting", "Impact.Map"},
    "Impact.Service.Manager": {"Impact.Service.Hosting"},
}
MIGRATION_PROJECTS = {
    "Impact.Gameplay.Core": {
        "Impact.Game.Runtime",
        "Impact.Client.Protocol",
        "Impact.Service.Contracts",
        "Impact.Service.Transport",
        "Impact.Persistence.Contracts",
        "Impact.World.Operations",
    },
    "Impact.Game": {
        "Impact.Gameplay.Core",
        "Impact.Game.Runtime",
        "Impact.Client.Protocol",
        "Impact.Service.Hosting",
        "Impact.Service.Contracts",
        "Impact.Service.Transport",
        "Impact.Persistence.Contracts",
        "Impact.Login",
        "Impact.World.Operations",
    },
    "Impact.Map": {
        "Impact.Gameplay.Core",
        "Impact.Client.Protocol",
        "Impact.Service.Contracts",
        "Impact.Persistence.Contracts",
        "Impact.Service.Transport",
        "Impact.Service.Hosting",
        "Impact.World.Operations",
    },
}


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    projects = {}
    problems = []
    for directory in (ROOT / "src/server", ROOT / "src/tools"):
        for path in directory.rglob("*.csproj"):
            document = ET.parse(path).getroot()
            references = [
                (path.parent / item.attrib["Include"]).resolve()
                for item in document.findall(".//ProjectReference")
            ]
            packages = [item.attrib["Include"] for item in document.findall(".//PackageReference")]
            frameworks = [
                item.attrib["Include"] for item in document.findall(".//FrameworkReference")
            ]
            executable = document.findtext(".//OutputType") in {"Exe", "WinExe"}
            projects[path.resolve()] = {
                "name": path.stem,
                "references": references,
                "packages": packages,
                "frameworks": frameworks,
                "executable": executable,
            }
    for project in projects.values():
        for reference in project["references"]:
            if reference not in projects:
                problems.append(
                    f"{project['name']}: unregistered production dependency {reference}"
                )
            elif projects[reference]["executable"]:
                problems.append(f"{project['name']}: cannot reference executable {reference.stem}")
        if project["name"] in PURE_PROJECTS:
            allowed = PURE_PROJECTS[project["name"]]
            actual = {reference.stem for reference in project["references"]}
            if actual - allowed:
                problems.append(
                    f"{project['name']}: forbidden references {sorted(actual - allowed)}"
                )
            if project["packages"]:
                problems.append(
                    f"{project['name']}: pure contract/protocol/transport library "
                    "has external packages"
                )
            allowed_frameworks = (
                {"Microsoft.AspNetCore.App"} if project["name"] == "Impact.Gateway" else set()
            )
            if set(project["frameworks"]) - allowed_frameworks:
                problems.append(
                    f"{project['name']}: pure library has an application framework reference"
                )
        if project["name"] in MIGRATION_PROJECTS:
            actual = {reference.stem for reference in project["references"]}
            if actual - MIGRATION_PROJECTS[project["name"]]:
                problems.append(
                    f"{project['name']}: forbidden migration references "
                    f"{sorted(actual - MIGRATION_PROJECTS[project['name']])}"
                )
            allowed_packages = (
                {"Microsoft.Data.Sqlite", "Npgsql"}
                if project["name"] == "Impact.Gameplay.Core"
                else set()
            )
            if set(project["packages"]) - allowed_packages:
                problems.append(f"{project['name']}: unexpected migration packages")
            allowed_frameworks = (
                {"Microsoft.AspNetCore.App"} if project["name"] == "Impact.Game" else set()
            )
            if set(project["frameworks"]) - allowed_frameworks:
                problems.append(f"{project['name']}: unexpected migration framework")
    names = {project["name"] for project in projects.values()}
    for name in (*PURE_PROJECTS, *MIGRATION_PROJECTS):
        if name not in names:
            problems.append(f"Missing foundation project {name}")
    for retired in ("Impact.Server.Compatibility", "Impact.Game.Compatibility"):
        if retired in names:
            problems.append(f"Retired migration project still registered: {retired}")
    foundation = json.loads((ROOT / "Hxsy.ServiceFoundation.slnf").read_text(encoding="utf-8"))
    included = {Path(path.replace("\\", "/")).stem for path in foundation["solution"]["projects"]}
    for name in (*PURE_PROJECTS, *MIGRATION_PROJECTS, "Impact.PersistenceHost"):
        if name not in included:
            problems.append(f"Missing production build root {name}")
    if any(
        "tests" in path.lower() or "launcher" in path.lower()
        for path in foundation["solution"]["projects"]
    ):
        problems.append("Foundation build must not include tests or the launcher")
    visiting, visited = set(), set()

    def visit(path: Path) -> None:
        if path in visiting:
            problems.append(f"Project dependency cycle at {path.stem}")
            return
        if path in visited or path not in projects:
            return
        visiting.add(path)
        for reference in projects[path]["references"]:
            visit(reference)
        visiting.remove(path)
        visited.add(path)

    for path in projects:
        visit(path)
    host = ET.parse(ROOT / "src/server/Compatibility/Impact.Server/Impact.Server.csproj").getroot()
    if host.findtext(".//EnableDefaultCompileItems") != "false":
        problems.append("Compatibility host must not compile the legacy application a second time")
    if [item.attrib["Include"] for item in host.findall(".//Compile")] != ["Program.cs"]:
        problems.append("Compatibility host must contain only its composition entry point")
    application_root = ROOT / "src/server/Shared/Impact.Gameplay.Core"
    application = ET.parse(application_root / "Impact.Gameplay.Core.csproj").getroot()
    legacy_sources = application.findall(".//Compile")
    if (
        legacy_sources
        or application.findtext(".//EnableDefaultCompileItems") == "false"
        or (application_root / "Program.cs").exists()
        or any(
            not (application_root / name).is_dir() for name in ("Domain", "Persistence", "Protocol")
        )
    ):
        problems.append(
            "Gameplay sources must live in their default-compiling class library, "
            "without a linked or executable second owner"
        )
    if any((application_root / name).exists() for name in ("Hosting", "Runtime")):
        problems.append("Gameplay core must not own the Game application or role scheduler")
    for name in ("Impact.Game", "Impact.Game.Runtime"):
        path = ROOT / "src/server/Services" / name
        document = ET.parse(path / f"{name}.csproj").getroot()
        if (
            document.findall(".//Compile")
            or document.findtext(".//EnableDefaultCompileItems") == "false"
            or (path / "Program.cs").exists()
        ):
            problems.append(f"{name}: application sources need one physical class-library owner")
    archive = next(
        project for project in projects.values() if project["name"] == "Impact.PersistenceHost"
    )
    if any(
        reference.stem in {"Impact.Game", "Impact.Login"} for reference in archive["references"]
    ):
        problems.append("Archive must not depend on a game or login application")
    sql = application.findall(".//EmbeddedResource")
    if (
        len(sql) != 1
        or sql[0].get("Include") != "Persistence/Postgres/Schema/*.sql"
        or sql[0].get("LogicalName")
        != "Impact.Server.Persistence.Postgres.Schema.%(Filename)%(Extension)"
    ):
        problems.append(
            "Moving the application assembly must preserve the PostgreSQL embedded-resource names"
        )
    result = {
        "production_projects": len(projects),
        "dependencies": {
            project["name"]: [reference.stem for reference in project["references"]]
            for project in projects.values()
        },
        "problems": problems,
    }
    if args.output:
        output = (ROOT / args.output).resolve()
        if not output.is_relative_to(ROOT / "work"):
            parser.error("Check output must remain under work/")
        output.parent.mkdir(parents=True, exist_ok=True)
        output.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    for problem in problems:
        print(problem)
    if not problems:
        print(
            f"PASS service dependencies: {len(projects)} production projects; "
            "no executable references or cycles"
        )
    return int(bool(problems))


if __name__ == "__main__":
    raise SystemExit(main())
