# Ashcombe Hall — ending illustrations (ChatGPT prompts)

## Cara pakai
1. Buka **satu chat baru** di ChatGPT untuk ketiga gambar (supaya gayanya konsisten).
2. Upload dulu `References/style_logo.png` + gambar referensi yang disebut di tiap ending, lalu tempel **Style** + prompt ending-nya.
3. Minta ukuran **landscape 3:2 (1536 × 1024)**. Kalau hasilnya belum pas, minta revisi di chat yang sama ("keep everything, but…").
4. Simpan hasilnya dengan nama persis:
   - `Escape.png`, `Truth.png`, `Possessed.png`
   - ke folder `Assets/_Project/Resources/Endings/`
5. Selesai. Game otomatis memakainya di layar ending (panel kiri, 900×600) dan di kartu galeri Endings. Tidak perlu setup.

Catatan: model buku Liber di game masih placeholder (kotak merah). Di prompt, buku dideskripsikan sebagai buku kuno bersampul kulit; jangan meniru kotaknya.

---

## Style (tempel di awal setiap prompt)

```
Use the attached Ashcombe Hall logo as the STYLE reference: a bold illustrated horror-poster look with thick black ink outlines, gritty speckled grunge texture, slightly cartoonish but eerie shapes, and a limited palette of blood red (#A90D01 to #DA0000), near-black, bone white (#E8DCC8) and small touches of muted purple. Victorian gothic setting, 1893. Landscape 3:2, 1536x1024. No logo, no title text, no UI, no border, no watermark.
```

---

## 1. Escape — "The Book Kept"
Upload: `style_logo.png`, `ref_front_door.png`, `ref_foyer.png`

```
[Style]

Scene: night, just outside the iron gates of Ashcombe Hall, a tall Victorian gothic manor with spires (the same mansion as in the logo) looming behind the gates under a huge blood-red moon, dead clawing trees on both sides. In the foreground, seen from behind, a lone figure in a long dark travelling coat walks away down the muddy road, an old leather-bound book clutched under the coat. The whole manor is dark except ONE window on the upper floor, glowing warm orange-red; in that window, barely visible, the outline of a single round pale eye watching. Mood: escape that is not really an escape, cold and uneasy. Leave the lower third fairly calm and dark.
```

---

## 2. Truth — "Unbound"
Upload: `style_logo.png`, `ref_healing_spirit.png`, `ref_ritual_circle.png`

```
[Style]

Scene: dawn over the ruins of Ashcombe Hall. The manor from the logo has collapsed into blackened beams, broken spires and smoking ash; the sky behind is pale gold and soft red as the sun rises (lighter than the other endings, hopeful but sad). Standing in a row on the ruins are SEVEN pale, translucent silhouettes made of soft light, fading into the morning: six Victorian household servants, each holding one item (a hand bell, a soup ladle, a broom, a lantern, a ring of keys, a candle), and, last, a young woman in an 1890s travelling dress (Eleanor), slightly turned back toward the viewer. In the foreground ashes, a single scorched page with faded handwriting. Mood: release, quiet farewell.
```

---

## 3. Possessed — "The New Keeper"
Upload: `style_logo.png`, `ref_eye_ghost.png`, `ref_effigy_statue.png`, `ref_liber_book.png` (hanya untuk posisi meja/altar)

```
[Style]

Scene: close-up, slightly from above, of an old open rule book on a dark wooden desk lit by a single guttering candle. The left page is printed in old type with the heading "Rules for the Keeper". On the right page, at the bottom, a NEW line freshly handwritten in dark red-black ink, still wet, the quill pen lying beside it: "Rule 8. Do not read the final page." A pale hand rests on the page, its fingers stained with the same ink. Around the edges, in the darkness behind the candlelight, the silhouettes of servants stand perfectly still, and several round floating eyes (like the attached eye creature, but in the logo's style) watch the book. Mood: the player has become the new Keeper; quiet, final, horrifying.
Make sure the handwritten text reads exactly: Rule 8. Do not read the final page.
```

---

## Referensi di folder `References/`
| File | Isi |
|---|---|
| `style_logo.png` | Logo, acuan gaya utama |
| `ending_escape.png`, `ending_truth.png`, `ending_possessed.png` | Layar ending saat ini; ilustrasi masuk ke panel kiri |
| `ref_foyer.png`, `ref_front_door.png` | Interior rumah dan pintu keluar |
| `ref_eye_ghost.png` | Musuh eye yang melayang |
| `ref_healing_spirit.png` | Roh hijau, sisa Eleanor |
| `ref_effigy_statue.png` | Effigy (zombie) |
| `ref_gargoyle.png` | Watcher / gargoyle |
| `ref_ritual_circle.png` | Lingkaran ritual + 7 sigil + altar |
| `ref_liber_book.png` | Posisi Liber di altar (modelnya placeholder) |
