#!/usr/bin/env python3
"""Generate client bootstrap manifest from candidate export snapshots."""

import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def main() -> None:
    candidate_dir = Path(
        "E:\\幻想神域模拟端\\hxsy-main\\work\\exports\\candidate-4b1b8d6f0af44f00a272ad05aedee96c"
    )
    summary_path = candidate_dir / "reference" / "summary.json"
    models_path = candidate_dir / "models.json"

    if not summary_path.exists() or not models_path.exists():
        print(f"error: candidate exports not found", file=sys.stderr)
        sys.exit(1)

    summary = json.loads(summary_path.read_text(encoding="utf-8"))
    models_data = json.loads(models_path.read_text(encoding="utf-8"))
    collisions_path = candidate_dir / "collisions.json"
    collisions_data = json.loads(collisions_path.read_text(encoding="utf-8")) if collisions_path.exists() else {"resources": []}

    # Build references list from sources (exclude scenes - they're handled separately)
    references = []
    scene_names = []
    for source in summary["sources"]:
        if source["kind"] == "scene":
            scene_names.append(source["name"])
            continue
        
        virtual_path = source.get("virtual_path")
        # For sources without virtual_path, use placeholder
        if not virtual_path:
            virtual_path = f"data/db/{source['name']}"
        
        ref = {
            "name": source["name"],
            "kind": source["kind"],
            "virtual_path": virtual_path,
            "resource_hash": source["resource_hash"],
            "container": source["container"],
            "sha256": source.get("sha256", ""),
        }
        references.append(ref)

    # Extract collision_names from collisions data
    collision_names = [
        col["resource_name"]
        for col in collisions_data["resources"]
    ]

    # Extract model_paths from models data
    model_paths = [model["virtual_path"] for model in models_data["resources"]]

    manifest = {
        "format_version": 1,
        "client_version": "18.0.1.62",
        "game_sha256": summary["game_sha256"],
        "packageindex_sha256": summary["packageindex_sha256"],
        "coverage": {
            "sources": len(references) + len(scene_names),  # Include scenes in sources count
            "map_scene_links": len(summary["map_scene_links"]),
            "models": len(model_paths),
            "collisions": len(collision_names),
            "cutscenes": len(scene_names),
        },
        "references": references,
        "model_paths": sorted(model_paths),
        "collision_names": sorted(collision_names),
        "cutscene_scenes": scene_names,
    }

    output_path = ROOT / "config" / "client-reference-steam-20250402.json"
    output_path.write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2, sort_keys=False) + "\n",
        encoding="utf-8",
    )
    print(f"✓ Generated manifest: {output_path}")
    print(f"  game_sha256: {manifest['game_sha256']}")
    print(f"  packageindex_sha256: {manifest['packageindex_sha256']}")
    print(f"  references: {len(references)}")
    print(f"  model_paths: {len(model_paths)}")
    print(f"  collision_names: {len(collision_names)}")
    print(f"  cutscene_scenes: {len(manifest['cutscene_scenes'])}")
    print(f"  coverage.sources: {manifest['coverage']['sources']}")
    print(f"  coverage.collisions: {manifest['coverage']['collisions']}")


if __name__ == "__main__":
    main()
