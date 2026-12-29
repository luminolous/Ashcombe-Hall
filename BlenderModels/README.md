# Blender Source Models — Ashcombe Hall: Midnight Adieu (FP P3D)

Folder ini menyimpan seluruh file sumber pemodelan 3D, rigging, dan animasi Blender (`.blend`) di luar `Assets/` agar tidak terimpor ganda oleh Unity. Hasil ekspor `.fbx` yang digunakan di dalam game berada di `Assets/_Project/Art/Models/`.

## Struktur Folder

- **`Characters/`** *(Anggota 1 — Character & Creature Artist, dibuat di Blender 5.x)*
  - `Volac.blend` → `Creatures/Volac.fbx` (Makhluk mata terbang, Armature Rig 23 tulang, 7 material, 3 animasi: `Idle`, `Chase`, `Attack`)
  - `Watcher.blend` → `Creatures/Watcher.fbx` (Patung Gargoyle penjaga, Armature Rig 10 tulang, 6 material + tekstur batu, 4 animasi: `Idle`, `Look Around`, `Alert`, `Scream`)

- **`HeroProps/`** *(Anggota 2 — Hero Props & Ritual Wing)*
  - `music-box.blend` → `MusicBox.fbx` (Kotak musik Victorian, balerina klasik, mekanisme sisir/silinder, animasi buka tutup + putar 8 detik)
  - `liber-vinculorum.blend` → `LiberVinculorum.fbx` (Buku ritual portrait, Armature Rig 8 tulang, animasi buka sampul & balik halaman, VFX halo sigil & bara merah)
  - `ritual-altar.blend` → `RitualAltar.fbx` (Altar batu Gotik 6 pilar, kain runner beludru merah, emblem sigil kuningan, 2 lilin altar)
  - `lectern.blend` → `Lectern.fbx` & `RulesBook.fbx` (Meja baca kayu bubut Foyer & buku terbuka *Rules for the Keeper*)
  - `sigil-plaque.blend` → `SigilPlaque.fbx` (Bingkai plakat batu oktagonal & cincin kuningan untuk 7 sigil lantai)
  - `sigil-symbols.blend` → `SigilSymbols.fbx` (7 simbol relief 3D kuningan: Candle, Bell, Ladle, Key, Needle, Broom, Lantern)
  - `ritual-circle.blend` → `RitualCircle.fbx` (Lingkaran sihir lantai 7-sisi custom dengan Heptagram Crimson & Gold)

- **`Environment/`** *(Anggota 3 — Environment Props & System Integrator)*
  - `FlashlightVintage.blend` → `FlashlightVintage.fbx` (Senter vintage kuningan & besi dengan lensa/reflektor menghadap `+Z`)
  - `BedroomKey.blend` → `BedroomKey.fbx` (Kunci kuningan Victoria berornamen oval untuk kamar Eleanor)
  - `StorageKey.blend` → `StorageKey.fbx` (Kunci besi tempa berkarat untuk ruang gudang)
  - `Candelabra.blend` → `Candelabra.fbx` (Tempat lilin kuningan & besi tempa untuk seluruh `CandleLight` & `ProximityCandle`)
  - `Sideboard.blend` → `Sideboard.fbx` (Lemari mahoni ruang makan dengan badan terpisah + 3 laci berongga fungsional)
