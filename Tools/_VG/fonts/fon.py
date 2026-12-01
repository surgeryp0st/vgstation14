"""
Reads Windows bitmap fonts (.fon: an NE executable holding FNT version 2/3 font resources).

Each FNT resource is one "strike": one pixel size of the font, with a bitmap per character.
"""
import struct


class Strike:
    def __init__(self, data):
        (version, _size) = struct.unpack_from("<HI", data, 0)
        self.version = version
        self.copyright = data[6:66].split(b"\0")[0].decode("latin-1")
        (_type, self.points, self.vert_res, self.horiz_res, self.ascent, self.internal_leading,
         self.external_leading) = struct.unpack_from("<HHHHHHH", data, 66)
        self.italic, self.underline, self.strikeout = data[80], data[81], data[82]
        (self.weight,) = struct.unpack_from("<H", data, 83)
        self.charset = data[85]
        (self.pix_width, self.pix_height) = struct.unpack_from("<HH", data, 86)
        self.pitch_and_family = data[90]
        (self.avg_width, self.max_width) = struct.unpack_from("<HH", data, 91)
        self.first_char, self.last_char, self.default_char, self.break_char = data[95], data[96], data[97], data[98]
        (face_offset,) = struct.unpack_from("<I", data, 105)
        self.face = data[face_offset:].split(b"\0")[0].decode("latin-1")

        table = 118 if version == 0x200 else 148
        entry = 4 if version == 0x200 else 6
        self.glyphs = {}
        for i in range(self.last_char - self.first_char + 1):
            off = table + i * entry
            if version == 0x200:
                width, bits = struct.unpack_from("<HH", data, off)
            else:
                width, bits = struct.unpack_from("<HI", data, off)
            columns = (width + 7) // 8
            rows = []
            for y in range(self.pix_height):
                row = []
                for x in range(width):
                    byte = data[bits + (x // 8) * self.pix_height + y]
                    row.append((byte >> (7 - x % 8)) & 1)
                rows.append(row)
            self.glyphs[self.first_char + i] = (width, rows)

    def __repr__(self):
        return (f"<{self.face} {self.points}pt h={self.pix_height} ascent={self.ascent} "
                f"leading={self.internal_leading} weight={self.weight} chars={self.first_char}-{self.last_char}>")


def read_fon(path):
    data = open(path, "rb").read()
    (ne,) = struct.unpack_from("<I", data, 0x3C)
    assert data[ne:ne + 2] == b"NE", "not an NE executable"
    (res_table,) = struct.unpack_from("<H", data, ne + 0x24)
    pos = ne + res_table
    (shift,) = struct.unpack_from("<H", data, pos)
    pos += 2
    strikes = []
    while True:
        (type_id,) = struct.unpack_from("<H", data, pos)
        if type_id == 0:
            break
        (count,) = struct.unpack_from("<H", data, pos + 2)
        pos += 8
        for _ in range(count):
            offset, length = struct.unpack_from("<HH", data, pos)
            pos += 12
            if type_id == 0x8008:  # RT_FONT
                start = offset << shift
                strikes.append(Strike(data[start:start + (length << shift)]))
    return strikes


if __name__ == "__main__":
    import sys
    for s in read_fon(sys.argv[1]):
        print(s)
