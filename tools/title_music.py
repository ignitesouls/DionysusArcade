# SPDX-License-Identifier: GPL-3.0-only
"""Puts a song on the title screen: writes Resources/ExtraMods/title-screen/files/sd.

    python tools/title_music.py song.wem
    python tools/title_music.py song.wem --seconds 89

The song has to be a .wem made by Wwise with the Vorbis codec. It loops for as long as the title screen is open. --seconds
is where it starts again (the end of the song without it), for songs that only loop well from an earlier point.

The title music is the file sd/wem/48/485927883.wem. The sound bank cs_smain.bnk has its size, its length in three places,
and a copy of the whole song, so a song of another length needs another bank. This starts from Battleship's every time.
"""
import argparse
import struct
import sys
from pathlib import Path

SONG = 485927883
TRACK = 547411112     # the music track that plays it
SEGMENT = 534166703   # the segment around that track, with its length and end marker
RESOURCES = Path(__file__).resolve().parent.parent / "src" / "Dionysus.App" / "Resources"


def song_seconds(wem):
    """The length of a Wwise Vorbis file, from its header."""
    if wem[:4] != b"RIFF" or wem[8:12] != b"WAVE":
        sys.exit("This isn't a .wem file made by Wwise. Renaming an .mp3 or .wav doesn't convert it.")
    at = 12
    while at + 8 <= len(wem):
        name, size = wem[at:at + 4], struct.unpack_from("<I", wem, at + 4)[0]
        if name == b"fmt ":
            codec = struct.unpack_from("<H", wem, at + 8)[0]
            if codec != 0xFFFF or size < 0x42:
                sys.exit(f"This .wem isn't Vorbis (codec {codec:#06x}). Convert it again with Vorbis as the codec.")
            channels, rate = struct.unpack_from("<HI", wem, at + 10)
            samples = struct.unpack_from("<I", wem, at + 8 + 24)[0]
            print(f"Song: {samples / rate:.2f} seconds, {rate} Hz, {channels} channels, {len(wem) / 1e6:.1f} MB")
            return samples / rate
        at += 8 + size + (size & 1)
    sys.exit("This .wem has no format header.")


def chunks(bank):
    at, result = 0, []
    while at < len(bank):
        size = struct.unpack_from("<I", bank, at + 4)[0]
        result.append([bank[at:at + 4], bytearray(bank[at + 8:at + 8 + size])])
        at += 8 + size
    return result


def replace_copy(index, data, wem):
    """The bank's own copy of the song. Every file in there starts at a multiple of 16."""
    new_index, new_data = bytearray(), bytearray()
    for at in range(0, len(index), 12):
        file, offset, size = struct.unpack_from("<III", index, at)
        content = wem if file == SONG else data[offset:offset + size]
        new_data += bytes(-len(new_data) % 16)
        new_index += struct.pack("<III", file, len(new_data), len(content))
        new_data += content
    return new_index, new_data


def find_object(objects, number):
    at = 4
    for _ in range(struct.unpack_from("<I", objects, 0)[0]):
        size, found = struct.unpack_from("<II", objects, at + 1)
        if found == number:
            return at + 5, size
        at += 5 + size
    sys.exit(f"The sound bank has no object {number}.")


def main():
    parser = argparse.ArgumentParser(description="Puts a song on Dionysus' title screen.")
    parser.add_argument("song", type=Path)
    parser.add_argument("--seconds", type=float, help="where the song starts again")
    parser.add_argument("--resources", type=Path, default=RESOURCES, help=argparse.SUPPRESS)
    args = parser.parse_args()

    wem = args.song.read_bytes()
    full = song_seconds(wem)
    seconds = args.seconds or full
    if not 0 < seconds <= full:
        sys.exit(f"--seconds has to be between 0 and {full:.2f}.")

    parts = chunks((args.resources / "Packs" / "Incursion" / "sd" / "cs_smain.bnk").read_bytes())
    bank = {name: content for name, content in parts}
    bank[b"DIDX"], bank[b"DATA"] = replace_copy(bank[b"DIDX"], bank[b"DATA"], wem)

    objects = bank[b"HIRC"]
    track, _ = find_object(objects, TRACK)
    if struct.unpack_from("<I", objects, track + 14)[0] != SONG:
        sys.exit("The sound bank isn't the one this script knows.")
    old_length = bytes(objects[track + 63:track + 71])
    new_length = struct.pack("<d", seconds * 1000)
    struct.pack_into("<I", objects, track + 18, len(wem))
    objects[track + 63:track + 71] = new_length

    segment, size = find_object(objects, SEGMENT)
    places = [at for at in range(segment, segment + size - 7) if objects[at:at + 8] == old_length]
    if len(places) != 2:
        sys.exit("The sound bank isn't the one this script knows.")
    for at in places:
        objects[at:at + 8] = new_length

    target = args.resources / "ExtraMods" / "title-screen" / "files" / "sd"
    song_file = target / "wem" / str(SONG)[:2] / f"{SONG}.wem"
    song_file.parent.mkdir(parents=True, exist_ok=True)
    song_file.write_bytes(wem)
    (target / "cs_smain.bnk").write_bytes(
        b"".join(name + struct.pack("<I", len(bank[name])) + bank[name] for name, _ in parts))
    print(f"It starts again after {seconds:.2f} seconds. Written to {target}")


if __name__ == "__main__":
    main()
