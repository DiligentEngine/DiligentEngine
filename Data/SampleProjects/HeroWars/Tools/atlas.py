#!/usr/bin/env python3
"""atlas.py <explosion folder> <out.png>: the enemy explosion's 16 frames (0.png .. 15.png, 64x64
each) packed into one 256x256 atlas, four frames a row, frame 0 top left. The Explosion behaviour
walks it by the sprite's UvRect, frame i at (i % 4, i // 4) quarters.

The original game drew the frames as a Stride sprite sheet of sixteen images; this engine's sprite
takes one texture and a sub rect, so the frames go into one texture. The frames are RGB on black
(no alpha): the prefab draws them additive, so the black adds nothing.

Plain Python (zlib and struct): a PNG reader for 8-bit, non-interlaced RGB or RGBA, and a writer.
"""
import os, struct, sys, zlib

FRAME, COLUMNS, COUNT = 64, 4, 16


def read_png(path):
    data = open(path, "rb").read()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise SystemExit("%s: not a PNG" % path)
    pos, idat, width = 8, b"", 0
    while pos < len(data):
        length, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + length]
        if kind == b"IHDR":
            width, height, depth, colour, _, _, interlace = struct.unpack(">IIBBBBB", body)
            if depth != 8 or colour not in (2, 6) or interlace:
                raise SystemExit("%s: only 8-bit non-interlaced RGB/RGBA is read" % path)
            channels = 3 if colour == 2 else 4
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length
    raw = zlib.decompress(idat)
    stride = width * channels
    rows, prev, i = [], bytearray(stride), 0
    for _ in range(height):
        f, line = raw[i], bytearray(raw[i + 1:i + 1 + stride])
        i += 1 + stride
        for x in range(stride):
            a = line[x - channels] if x >= channels else 0
            b = prev[x]
            c = prev[x - channels] if x >= channels else 0
            if f == 1:
                line[x] = (line[x] + a) & 255
            elif f == 2:
                line[x] = (line[x] + b) & 255
            elif f == 3:
                line[x] = (line[x] + ((a + b) >> 1)) & 255
            elif f == 4:
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                line[x] = (line[x] + (a if pa <= pb and pa <= pc else b if pb <= pc else c)) & 255
        rows.append(line)
        prev = line
    # Always RGBA out.
    if channels == 3:
        rows = [bytearray(b for px in range(width) for b in (r[px * 3], r[px * 3 + 1], r[px * 3 + 2], 255))
                for r in rows]
    return width, height, rows


def write_png(path, width, height, rows):
    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)
    raw = b"".join(b"\x00" + bytes(r) for r in rows)
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0))
           + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))
    open(path, "wb").write(png)


def main():
    folder, out = sys.argv[1], sys.argv[2]
    size = FRAME * COLUMNS
    atlas = [bytearray(size * 4) for _ in range(size)]
    for i in range(COUNT):
        w, h, rows = read_png(os.path.join(folder, "%d.png" % i))
        if (w, h) != (FRAME, FRAME):
            raise SystemExit("frame %d is %dx%d, not %dx%d" % (i, w, h, FRAME, FRAME))
        ox, oy = (i % COLUMNS) * FRAME, (i // COLUMNS) * FRAME
        for y in range(FRAME):
            atlas[oy + y][ox * 4:(ox + FRAME) * 4] = rows[y]
    write_png(out, size, size, atlas)
    print("wrote", out)


if __name__ == "__main__":
    main()
