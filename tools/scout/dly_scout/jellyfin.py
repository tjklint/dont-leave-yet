"""Read movies from a Jellyfin server so they can be scanned without typing ids."""

from __future__ import annotations

import json
import urllib.parse
import urllib.request

from .scout import Movie

MID_TAGS = {"duringcreditsstinger", "mid-credits scene"}
POST_TAGS = {"aftercreditsstinger", "post-credits scene"}
ANY_TAGS = {"stay after the credits"}


def _get(server: str, api_key: str, path: str):
    req = urllib.request.Request(
        f"{server.rstrip('/')}{path}",
        headers={"Authorization": f'MediaBrowser Token="{api_key}"'},
    )
    with urllib.request.urlopen(req, timeout=30) as resp:
        return json.load(resp)


def movies(server: str, api_key: str, path_map: list[tuple[str, str]] | None = None, flagged_only: bool = True) -> list[Movie]:
    # Without a user, /Items only returns part of the library, so ask as an administrator.
    users = _get(server, api_key, "/Users")
    admin = next((u["Id"] for u in users if (u.get("Policy") or {}).get("IsAdministrator")), users[0]["Id"] if users else None)
    query = urllib.parse.urlencode({
        "IncludeItemTypes": "Movie",
        "Recursive": "true",
        "Fields": "Path,Tags,ProviderIds",
        "IsVirtualItem": "false",
        **({"UserId": admin} if admin else {}),
    })
    items = _get(server, api_key, f"/Items?{query}")["Items"]
    found: dict[int, Movie] = {}
    for m in (to_movie(i, path_map or []) for i in items):
        if m and (m.flags or not flagged_only):
            # The same movie can be in two libraries; keep the copy with the most flags.
            if m.tmdb_id not in found or sum(m.flags.values()) > sum(found[m.tmdb_id].flags.values()):
                found[m.tmdb_id] = m
    return sorted(found.values(), key=lambda m: m.title.lower())


def to_movie(item: dict, path_map: list[tuple[str, str]]) -> Movie | None:
    tmdb = (item.get("ProviderIds") or {}).get("Tmdb")
    path = item.get("Path")
    if not tmdb or not str(tmdb).isdigit() or not path:
        return None
    for server_prefix, local_prefix in path_map:
        if path.startswith(server_prefix):
            path = local_prefix + path[len(server_prefix):]
            break
    tags = {t.lower() for t in item.get("Tags") or []}
    mid = bool(tags & MID_TAGS)
    post = bool(tags & POST_TAGS)
    flags = {"mid": mid, "post": post} if (mid or post or tags & ANY_TAGS) else {}
    return Movie(path, int(tmdb), item.get("Name", "").strip(), item.get("ProductionYear"), flags)
