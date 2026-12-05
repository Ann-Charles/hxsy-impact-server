"""Check the native local login callback, including its loopback-only guard."""

import ctypes
import json
import os
import tempfile
import threading
import time
import unittest
from ctypes import wintypes
from pathlib import Path
from unittest.mock import patch


@unittest.skipUnless(os.name == "nt", "Windows x64 bridge")
class LocalPlatformTests(unittest.TestCase):
    def pump_messages(self, duration=0.15):
        user32 = ctypes.WinDLL("user32", use_last_error=True)
        user32.PeekMessageW.argtypes = [
            ctypes.POINTER(wintypes.MSG),
            wintypes.HWND,
            wintypes.UINT,
            wintypes.UINT,
            wintypes.UINT,
        ]
        user32.PeekMessageW.restype = wintypes.BOOL
        user32.DispatchMessageW.argtypes = [ctypes.POINTER(wintypes.MSG)]
        user32.DispatchMessageW.restype = ctypes.c_ssize_t
        message = wintypes.MSG()
        deadline = time.monotonic() + duration
        while time.monotonic() < deadline:
            while user32.PeekMessageW(ctypes.byref(message), None, 0, 0, 1):
                user32.DispatchMessageW(ctypes.byref(message))
            time.sleep(0.005)

    def test_callback_requires_local_directory_endpoint_and_account(self):
        library_path = (
            Path(__file__).resolve().parents[1] / "work/build/Impact.LocalPlatform/XLSDKWinLibR.dll"
        )
        if not library_path.exists():
            self.skipTest("Run task launcher:build first")
        library = ctypes.CDLL(str(library_path))
        callback_type = ctypes.CFUNCTYPE(None, ctypes.c_char_p, ctypes.c_char_p)
        received = []
        callback_threads = []

        @callback_type
        def callback(account, payload):
            received.append((account.decode(), json.loads(payload)))
            callback_threads.append(threading.get_ident())

        library.Native_SetLoginDataCB.argtypes = [callback_type]
        library.Native_SetLoginDataCB.restype = None
        library.Native_Login.argtypes = []
        library.Native_Login.restype = None
        library.Native_SetLoginDataCB(callback)
        previous_directory = Path.cwd()
        temporary_root = library_path.parents[2] / "tmp" / "local-platform-tests"
        temporary_root.mkdir(parents=True, exist_ok=True)
        try:
            with tempfile.TemporaryDirectory(dir=temporary_root) as directory:
                os.chdir(directory)
                with patch.dict(
                    os.environ,
                    {
                        "IMPACT_LOCAL_ACCOUNT": "localplayer",
                        "IMPACT_LOCAL_ROOT": directory,
                        "IMPACT_LOCAL_TOKEN": "A" * 64,
                    },
                ):
                    Path("connect.ini").write_text("Server=192.0.2.1,6546\n")
                    library.Native_Login()
                    self.pump_messages()
                    self.assertEqual(received, [])
                    Path("connect.ini").write_text("Server=127.0.0.1,6546\n")
                    library.Native_Login()
                    self.assertEqual(received, [], "Callback must run after Native_Login returns")
                    self.pump_messages()
                    self.assertEqual(len(received), 1)
                    self.assertEqual(callback_threads, [threading.get_ident()])
                    self.assertEqual(received[0][0], "localplayer")
                    self.assertEqual(received[0][1]["token"], "A" * 64)
                    for bad_token in (
                        "",
                        "impact-local-only",
                        "A" * 63,
                        "A" * 65,
                        '"' * 64,
                        "G" * 64,
                    ):
                        os.environ["IMPACT_LOCAL_TOKEN"] = bad_token
                        library.Native_Login()
                        self.pump_messages()
                        self.assertEqual(
                            len(received),
                            1,
                            "Malformed/missing tickets must not fall back to fixed authentication",
                        )
                    del os.environ["IMPACT_LOCAL_TOKEN"]
                    library.Native_Login()
                    self.pump_messages()
                    self.assertEqual(len(received), 1, "No launcher ticket must refuse callback")
                    os.environ["IMPACT_LOCAL_TOKEN"] = "B" * 64
                    os.environ["IMPACT_LOCAL_ACCOUNT"] = "bad account"
                    library.Native_Login()
                    self.pump_messages()
                    self.assertEqual(len(received), 1)
                    del os.environ["IMPACT_LOCAL_ACCOUNT"]
                    del os.environ["IMPACT_LOCAL_ROOT"]
                    Path("impact-local.ini").write_text(
                        f"[Local]\nAccount=localplayer\nRuntime={directory}\n"
                    )
                    library.Native_Login()
                    self.assertEqual(len(received), 1)
                    self.pump_messages()
                    self.assertEqual(len(received), 2)
                    self.assertEqual(received[-1][1]["token"], "B" * 64)
                    library.Native_Login()
                    os.environ["IMPACT_LOCAL_ACCOUNT"] = "latestplayer"
                    os.environ["IMPACT_LOCAL_ROOT"] = directory
                    library.Native_Login()
                    self.pump_messages()
                    self.assertEqual(len(received), 3, "Repeated requests must deliver only once")
                    self.assertEqual(received[-1][0], "latestplayer")
                    library.Native_Login()
                    library.Native_SetLoginDataCB(callback_type())
                    self.pump_messages()
                    self.assertEqual(len(received), 3, "Unregistering must cancel pending login")
                    os.chdir(previous_directory)
        finally:
            os.chdir(previous_directory)
            library.Native_SetLoginDataCB(callback_type())
