"""Lossless encoding selection for archived Impact reference exports."""


def detect_encoding(payload: bytes) -> str:
    for name, codec in (("utf-8-sig", "utf-8-sig"), ("big5", "cp950")):
        try:
            payload.decode(codec)
            return name
        except UnicodeError:
            pass
    return "latin-1"


def resolve_encoding(payload: bytes, declared: str) -> str:
    # Early exports used Python big5 rather than Windows CP950. A CP950-only
    # character made the entire file fall back to Latin-1, including Chinese.
    return detect_encoding(payload) if declared == "latin-1" else declared
