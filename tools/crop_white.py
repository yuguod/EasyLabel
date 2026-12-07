# -*- coding: utf-8 -*-
"""裁剪 PNG 白边（纯标准库实现，无 PIL 依赖）。"""
import struct
import sys
import zlib


def read_png(path):
    with open(path, "rb") as fp:
        data = fp.read()
    assert data[:8] == b"\x89PNG\r\n\x1a\n", "not a png"
    pos = 8
    idat = bytearray()
    width = height = bit_depth = color_type = None
    while pos < len(data):
        length = struct.unpack(">I", data[pos:pos + 4])[0]
        ctype = data[pos + 4:pos + 8]
        chunk = data[pos + 8:pos + 8 + length]
        pos += 12 + length
        if ctype == b"IHDR":
            width, height, bit_depth, color_type = struct.unpack(">IIBB", chunk[:10])
        elif ctype == b"IDAT":
            idat.extend(chunk)
        elif ctype == b"IEND":
            break
    assert bit_depth == 8, "only 8-bit supported"
    channels = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[color_type]
    assert color_type != 3, "palette not supported"
    raw = zlib.decompress(bytes(idat))
    stride = width * channels
    out = bytearray(height * stride)
    prev = bytearray(stride)
    i = 0
    for y in range(height):
        f = raw[i]
        i += 1
        line = bytearray(raw[i:i + stride])
        i += stride
        if f == 1:
            for x in range(channels, stride):
                line[x] = (line[x] + line[x - channels]) & 0xFF
        elif f == 2:
            for x in range(stride):
                line[x] = (line[x] + prev[x]) & 0xFF
        elif f == 3:
            for x in range(stride):
                left = line[x - channels] if x >= channels else 0
                line[x] = (line[x] + ((left + prev[x]) >> 1)) & 0xFF
        elif f == 4:
            for x in range(stride):
                a = line[x - channels] if x >= channels else 0
                b = prev[x]
                c = prev[x - channels] if x >= channels else 0
                p = a + b - c
                pa, pb, pc = abs(p - a), abs(p - b), abs(p - c)
                pred = a if (pa <= pb and pa <= pc) else (b if pb <= pc else c)
                line[x] = (line[x] + pred) & 0xFF
        out[y * stride:(y + 1) * stride] = line
        prev = line
    return width, height, channels, out


def write_png(path, width, height, channels, pixels):
    color_type = {1: 0, 3: 2, 4: 4, 2: 6}[channels]
    stride = width * channels
    raw = bytearray()
    for y in range(height):
        raw.append(0)
        raw.extend(pixels[y * stride:(y + 1) * stride])

    def chunk(ctype, payload):
        return (struct.pack(">I", len(payload)) + ctype + payload +
                struct.pack(">I", zlib.crc32(ctype + payload) & 0xFFFFFFFF))

    ihdr = struct.pack(">IIBBBBB", width, height, 8, color_type, 0, 0, 0)
    data = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) +
            chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))
    with open(path, "wb") as fp:
        fp.write(data)


def is_whiteish(line, x, channels):
    """接近白色视为背景（RGB 都 >= 245，或 alpha 很小）。"""
    base = x * channels
    if channels in (2, 4) and line[base + channels - 1] <= 10:
        return True
    r = line[base]
    g = line[base + 1] if channels >= 3 else r
    b = line[base + 2] if channels >= 3 else r
    return r >= 245 and g >= 245 and b >= 245


def crop_white(path, out_path, pad=12):
    width, height, channels, pixels = read_png(path)
    stride = width * channels
    min_x, min_y = width, height
    max_x, max_y = -1, -1
    for y in range(height):
        line = pixels[y * stride:(y + 1) * stride]
        for x in range(width):
            if not is_whiteish(line, x, channels):
                if x < min_x:
                    min_x = x
                if x > max_x:
                    max_x = x
                if y < min_y:
                    min_y = y
                if y > max_y:
                    max_y = y
    if max_x < 0:
        print("no content found")
        return
    x0 = max(0, min_x - pad)
    y0 = max(0, min_y - pad)
    x1 = min(width, max_x + 1 + pad)
    y1 = min(height, max_y + 1 + pad)
    cw, ch = x1 - x0, y1 - y0
    out = bytearray(cw * ch * channels)
    for y in range(ch):
        src = (y0 + y) * stride + x0 * channels
        out[y * cw * channels:(y + 1) * cw * channels] = pixels[src:src + cw * channels]
    write_png(out_path, cw, ch, channels, out)
    print("bbox: (%d,%d)-(%d,%d)  cropped: %dx%d -> %dx%d" %
          (min_x, min_y, max_x, max_y, width, height, cw, ch))


if __name__ == "__main__":
    crop_white(sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else sys.argv[1])
