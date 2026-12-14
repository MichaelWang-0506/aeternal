#!/usr/bin/env python3
"""MCP server for the Unity editor that has this project open.

Speaks MCP over stdio (newline-delimited JSON-RPC) and forwards each tool call to the HTTP
bridge inside the editor (Assets/Editor/McpBridge.cs), whose port and token it reads from
<project>/Library/McpBridge.json. Standard library only; works with Python 3.8+.

Registered for Claude Code in .mcp.json at the repository root. The project is the
repository this file sits in, or the path in the UNITY_PROJECT environment variable.

    echo '{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"unity_state","arguments":{}}}' \
        | python3 tools/unity-mcp/server.py
"""
import json
import os
import socket
import sys
import time
import urllib.error
import urllib.request

PROJECT = os.environ.get("UNITY_PROJECT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
INFO = os.path.join(PROJECT, "Library", "McpBridge.json")
OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))  # never through a proxy

REQUEST_TIMEOUT = 60      # seconds Unity gets to answer one command
CONNECT_RETRY = 15        # seconds to keep trying while the bridge is down (script reload)
REFRESH_TIMEOUT = 180     # default seconds unity_refresh waits for import and compilation

TARGET = ("A scene path (Canvas/Panel/Button), an instance id from unity_hierarchy, "
          "an object name, or an asset path starting with Assets/.")


def tool(name, description, properties=None, required=None):
    return {"name": name, "description": description,
            "inputSchema": {"type": "object", "properties": properties or {}, "required": required or []}}


TOOLS = [
    tool("unity_state",
         "Editor status: Unity version, play/pause, compiling, compile error count, open scenes, selection."),
    tool("unity_console",
         "Recent Unity console lines captured by the bridge (newest last) and the current compile errors.",
         {"count": {"type": "integer", "description": "Lines to return (default 50)."},
          "type": {"type": "string", "enum": ["all", "warning", "error"],
                   "description": "all (default), warning (warnings and errors) or error."},
          "contains": {"type": "string", "description": "Only lines containing this text."},
          "stack": {"type": "boolean", "description": "Include stack traces."},
          "clear": {"type": "boolean", "description": "Forget the captured lines afterwards."}}),
    tool("unity_refresh",
         "Import changed files and recompile scripts (what focusing the editor does), wait until Unity is "
         "ready again, then report the state and any compile errors. Call after editing files on disk.",
         {"forceRecompile": {"type": "boolean", "description": "Recompile all scripts even if none changed."},
          "timeout": {"type": "integer", "description": "Seconds to wait (default %d)." % REFRESH_TIMEOUT}}),
    tool("unity_play",
         "Control play mode.",
         {"action": {"type": "string", "enum": ["play", "stop", "pause", "resume", "step"]}}, ["action"]),
    tool("unity_hierarchy",
         "The open scenes as an indented tree: name [instance id] : components. In play mode includes DontDestroyOnLoad.",
         {"root": {"type": "string", "description": "Only this object's subtree. " + TARGET},
          "depth": {"type": "integer", "description": "Levels below each root (default 3)."},
          "components": {"type": "boolean", "description": "List component types (default true)."},
          "includeInactive": {"type": "boolean", "description": "Include inactive objects (default true)."}}),
    tool("unity_inspect",
         "Read an object. A GameObject without 'component' gives its components and children; with 'component', "
         "or for an asset such as a ScriptableObject, gives the serialized properties as the Inspector shows them.",
         {"target": {"type": ["string", "integer"], "description": TARGET},
          "component": {"type": "string", "description": "Component type name, e.g. Transform or CardUI."},
          "index": {"type": "integer", "description": "Which one, when several components share the type (default 0)."},
          "depth": {"type": "integer", "description": "Nesting depth for structs and lists (default 3)."}},
         ["target"]),
    tool("unity_set_property",
         "Set one serialized property (undoable). 'property' is the serialized path as unity_inspect prints it, "
         "e.g. m_LocalPosition, costAP, effects.Array.data[0].magnitude. Values: numbers, booleans, strings, "
         "enum names, [x,y,z] for vectors (rotations as Euler angles), #RRGGBBAA for colours, and for object "
         "references a target string or null. Setting a list's own path changes its size. Call unity_save to "
         "write assets and scenes to disk.",
         {"target": {"type": ["string", "integer"], "description": TARGET},
          "component": {"type": "string", "description": "Component type name; omit for assets."},
          "index": {"type": "integer"},
          "property": {"type": "string"},
          "value": {}},
         ["target", "property", "value"]),
    tool("unity_edit_object",
         "Create or change a GameObject in the open scene (undoable).",
         {"action": {"type": "string",
                     "enum": ["create", "delete", "set_active", "rename", "reparent", "add_component", "remove_component"]},
          "target": {"type": ["string", "integer"], "description": "The object (not for create). " + TARGET},
          "name": {"type": "string", "description": "For create and rename."},
          "parent": {"type": ["string", "integer", "null"], "description": "For create and reparent; null moves to the scene root."},
          "active": {"type": "boolean", "description": "For set_active."},
          "component": {"type": "string", "description": "Type name for add_component / remove_component."},
          "index": {"type": "integer"}},
         ["action"]),
    tool("unity_menu",
         "Run an editor menu item by its path, e.g. 'Assets/Reimport All' or 'Window/General/Game'.",
         {"path": {"type": "string"}}, ["path"]),
    tool("unity_open_scene",
         "Open a scene in the editor (not in play mode).",
         {"path": {"type": "string", "description": "e.g. Assets/Scenes/MainMenu.unity"},
          "additive": {"type": "boolean"},
          "unsaved": {"type": "string", "enum": ["refuse", "save", "discard"],
                      "description": "What to do with unsaved changes in the open scenes (default refuse)."}},
         ["path"]),
    tool("unity_save", "Save the open scenes and all changed assets to disk."),
    tool("unity_find_assets",
         "Search the Asset Database with Unity's search syntax, e.g. 't:CardData Zeus', 't:Scene', 't:Prefab Enemy'.",
         {"filter": {"type": "string"},
          "folder": {"type": "string", "description": "Limit to a folder, e.g. Assets/Scriptable Objects."},
          "limit": {"type": "integer", "description": "Default 100."}},
         ["filter"]),
    tool("unity_screenshot",
         "A PNG of the Game view (needs the Game tab visible; otherwise falls back to rendering the scene's "
         "cameras without overlay UI).",
         {"maxWidth": {"type": "integer", "description": "Downscale to this width (default 1280; 0 keeps full size)."}}),
    tool("unity_invoke",
         "Call a static C# method in the editor by reflection, e.g. type 'Aeternal.EditorTools.PlaytestBuild', "
         "method 'Build'. Arguments may be strings, numbers, booleans, enum names, or a target string for "
         "UnityEngine.Object parameters.",
         {"type": {"type": "string", "description": "Full or short type name."},
          "method": {"type": "string"},
          "args": {"type": "array", "items": {}}},
         ["type", "method"]),
]


class BridgeError(Exception):
    pass


def call_unity(command, args=None, retry=CONNECT_RETRY, timeout=REQUEST_TIMEOUT):
    """Sends one command to the editor and returns its result; raises BridgeError with a readable reason."""
    deadline = time.time() + retry
    while True:
        try:
            with open(INFO) as f:
                info = json.load(f)
            request = urllib.request.Request(
                "http://127.0.0.1:%d/" % info["port"],
                data=json.dumps({"command": command, "args": args or {}}).encode("utf-8"),
                headers={"X-Unity-Token": info["token"], "Content-Type": "application/json"})
            with OPENER.open(request, timeout=timeout) as response:
                body = json.loads(response.read().decode("utf-8"))
            if not body.get("ok"):
                raise BridgeError(body.get("error", "Unity reported an error."))
            return body.get("result")
        except urllib.error.HTTPError as e:
            # 503: scripts reloading (retry); 403: the token changed with a new editor session (re-read and retry).
            try:
                reason = json.loads(e.read().decode("utf-8")).get("error", str(e))
            except Exception:
                reason = str(e)
            if e.code not in (403, 503) or time.time() > deadline:
                raise BridgeError(reason)
        except (socket.timeout, TimeoutError):
            raise BridgeError(
                "Unity did not answer within %d s. The editor may be busy (importing, a modal dialog) or "
                "throttled in the background; the command may still run." % timeout)
        except (FileNotFoundError, ValueError, KeyError, urllib.error.URLError, ConnectionError) as e:
            if isinstance(e, urllib.error.URLError) and isinstance(e.reason, (socket.timeout, TimeoutError)):
                raise BridgeError("Unity did not answer within %d s." % timeout)
            if time.time() > deadline:
                raise BridgeError(
                    "Cannot reach the Unity editor for %s. Open the project in Unity and focus its window once "
                    "so Assets/Editor/McpBridge.cs compiles; if scripts have compile errors the bridge keeps "
                    "running the last good build. (%s)" % (PROJECT, e))
        time.sleep(0.5)


def refresh(args):
    """Refresh, then wait until Unity has stopped importing and compiling (the bridge drops out during a reload)."""
    timeout = int(args.get("timeout") or REFRESH_TIMEOUT)
    call_unity("refresh", {"forceRecompile": bool(args.get("forceRecompile"))}, timeout=max(REQUEST_TIMEOUT, timeout))
    deadline = time.time() + timeout
    time.sleep(1.5)   # compilation starts a tick or two after the refresh returns
    ready, state = 0, None
    while ready < 2:
        if time.time() > deadline:
            return "Unity was still busy after %d s. Last state: %s" % (timeout, json.dumps(state))
        try:
            state = call_unity("state", retry=0, timeout=10)
            ready = 0 if state["isCompiling"] or state["isUpdating"] else ready + 1
        except BridgeError:
            ready = 0
        time.sleep(0.5)
    console = call_unity("console", {"type": "error", "count": 10})
    lines = ["Unity is ready. playing=%s, compile errors=%d" % (state["isPlaying"], len(console["compileErrors"]))]
    lines += console["compileErrors"]
    if state["isPlaying"]:
        lines.append("Note: in play mode Unity may postpone recompiling until play mode stops.")
    return "\n".join(lines)


def run_tool(name, args):
    """Returns the MCP content list for one tool call."""
    if name == "unity_refresh":
        return [{"type": "text", "text": refresh(args)}]
    result = call_unity(name[len("unity_"):], args)
    if name == "unity_screenshot":
        return [{"type": "image", "data": result["png"], "mimeType": "image/png"},
                {"type": "text", "text": "%dx%d. Source: %s." % (result["width"], result["height"], result["source"])}]
    text = result if isinstance(result, str) else json.dumps(result, indent=1, ensure_ascii=False)
    return [{"type": "text", "text": text}]


def handle(message):
    """One JSON-RPC message in, the response out (None for notifications)."""
    method, msg_id = message.get("method"), message.get("id")
    if msg_id is None:
        return None
    if method == "initialize":
        result = {"protocolVersion": (message.get("params") or {}).get("protocolVersion", "2024-11-05"),
                  "capabilities": {"tools": {}},
                  "serverInfo": {"name": "unity-editor", "version": "1.0.0"}}
    elif method == "ping":
        result = {}
    elif method == "tools/list":
        result = {"tools": TOOLS}
    elif method == "tools/call":
        params = message.get("params") or {}
        name = params.get("name", "")
        if name not in [t["name"] for t in TOOLS]:
            return {"jsonrpc": "2.0", "id": msg_id, "error": {"code": -32602, "message": "Unknown tool: %s" % name}}
        try:
            result = {"content": run_tool(name, params.get("arguments") or {}), "isError": False}
        except BridgeError as e:
            result = {"content": [{"type": "text", "text": str(e)}], "isError": True}
    else:
        return {"jsonrpc": "2.0", "id": msg_id, "error": {"code": -32601, "message": "Method not found: %s" % method}}
    return {"jsonrpc": "2.0", "id": msg_id, "result": result}


def main():
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            response = handle(json.loads(line))
        except Exception as e:  # a bug here must not kill the session
            response = {"jsonrpc": "2.0", "id": None, "error": {"code": -32603, "message": "%s: %s" % (type(e).__name__, e)}}
        if response is not None:
            sys.stdout.write(json.dumps(response, ensure_ascii=False) + "\n")
            sys.stdout.flush()


if __name__ == "__main__":
    main()
