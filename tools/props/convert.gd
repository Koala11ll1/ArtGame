# Turns the downloaded prop packs into game/assets/props/*.glb: one mesh each, metres, standing on the origin with the
# long side along X, fewer triangles, small JPEG textures. Put the sources next to this script (names below) in an
# empty folder with an empty project.godot, then:
#   godot --headless --path DIR --import
#   godot --headless --path DIR -s convert.gd -- ABSOLUTE/game/assets/props
extends SceneTree

# name: [source file, meshes to keep ("" = all), scale, target triangles (0 = keep), textures [albedo, normal, orm or roughness], size]
const PROPS := {
	"ammo_box": ["wooden.fbx", ["crate", "latch"], 1.0, 3000, ["wooden_base_color.jpg", "wooden_normal_map.jpg", "wooden_ao_metallic_roughness.jpg"], 1024],
	"ammo_lid": ["wooden.fbx", ["lid"], 1.0, 1200, ["wooden_base_color.jpg", "wooden_normal_map.jpg", "wooden_ao_metallic_roughness.jpg"], 1024],
	"crate": ["military.fbx", ["Crate"], 1.0, 0, ["military_crate_albedo.jpg", "military_crate_normal.png", "military_crate_roughness.jpg"], 1024],
	"crate_old": ["crates_mines.fbx", ["Crate1", "Lid1"], 0.5, 0, ["Crate.png"], 512],
	"mine": ["crates_mines.fbx", ["Mine2"], 0.5, 0, ["Mines.png"], 512],
	"barricade_stone": ["stone.fbx", [], 100.0, 0, ["barricades_props_atlas_diff.png"], 512],
	"barricade_concrete": ["concrete.fbx", [], 100.0, 0, ["barricades_props_atlas_diff.png"], 512],
	"jerrycan": ["jerrycan.fbx", [], 1.0, 1800, ["jerrycan_base_color.jpg", "jerrycan_normal.jpg", "jerrycan_ao_metallic_roughness.jpg"], 512],
	"sandbags": ["Sandbags.fbx", ["Sandbags_Line_1"], 0.5, 2500, ["Sandbags_BaseColor.png", "Sandbags_Normal.png", "Sandbags_Roughness.png"], 512],
	"bunker": ["SanPedroBunker.obj", [], 1.0, 30000, ["SanPedroBunker_u1_v1_diffuse.jpeg"], 2048],
}

func _init():
	var out: String = OS.get_cmdline_user_args()[0]
	for name in PROPS:
		var p: Array = PROPS[name]
		var res = load("res://" + p[0])
		var found := []
		if res is Mesh:
			found.append([res, Transform3D()])
		else:
			collect(res.instantiate(), Transform3D(), p[1], found)
		var mesh := build(found, p[2], p[3])
		mesh.surface_set_material(0, material(name, p[4], p[5]))
		var node := MeshInstance3D.new()
		node.name = name
		node.mesh = mesh
		var doc := GLTFDocument.new()
		doc.image_format = "JPEG"
		doc.lossy_quality = 0.82
		var state := GLTFState.new()
		var err := doc.append_from_scene(node, state)
		if err == OK:
			err = doc.write_to_filesystem(state, out.path_join(name + ".glb"))
		print(name, " tris=", mesh.surface_get_array_index_len(0) / 3, " size=", mesh.get_aabb().size, " err=", err)
	quit()

func collect(n: Node, t: Transform3D, keep: Array, found: Array):
	if n is Node3D:
		t = t * n.transform
	if n is MeshInstance3D and (keep.is_empty() or n.name in keep):
		found.append([n.mesh, t])
	for c in n.get_children():
		collect(c, t, keep, found)

func build(found: Array, scale: float, target: int) -> ArrayMesh:
	var v := PackedVector3Array()
	var n := PackedVector3Array()
	var uv := PackedVector2Array()
	var idx := PackedInt32Array()
	for pair in found:
		var mesh: Mesh = pair[0]
		var t: Transform3D = pair[1]
		var turn := t.basis.inverse().transposed()
		for s in mesh.get_surface_count():
			var a := mesh.surface_get_arrays(s)
			var base := v.size()
			for i in a[Mesh.ARRAY_VERTEX].size():
				v.append(t * a[Mesh.ARRAY_VERTEX][i] * scale)
				n.append((turn * a[Mesh.ARRAY_NORMAL][i]).normalized())
				uv.append(a[Mesh.ARRAY_TEX_UV][i])
			if a[Mesh.ARRAY_INDEX]:
				for i in a[Mesh.ARRAY_INDEX]:
					idx.append(base + i)
			else:
				for i in a[Mesh.ARRAY_VERTEX].size():
					idx.append(base + i)
	# Stand it on the origin, long side along X
	var box := AABB(v[0], Vector3.ZERO)
	for p in v:
		box = box.expand(p)
	var foot := Vector3(box.get_center().x, box.position.y, box.get_center().z)
	var spin := Basis(Vector3.UP, PI / 2) if box.size.z > box.size.x else Basis()
	for i in v.size():
		v[i] = spin * (v[i] - foot)
		n[i] = spin * n[i]
	if target > 0 and idx.size() / 3 > target:
		idx = simpler(v, n, uv, idx, target)
	# Drop the vertices nothing uses any more
	var used := {}
	var v2 := PackedVector3Array()
	var n2 := PackedVector3Array()
	var uv2 := PackedVector2Array()
	for i in idx.size():
		var old := idx[i]
		if not used.has(old):
			used[old] = v2.size()
			v2.append(v[old])
			n2.append(n[old])
			uv2.append(uv[old])
		idx[i] = used[old]
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = v2
	arrays[Mesh.ARRAY_NORMAL] = n2
	arrays[Mesh.ARRAY_TEX_UV] = uv2
	arrays[Mesh.ARRAY_INDEX] = idx
	var out := ArrayMesh.new()
	out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	return out

# The engine's own level-of-detail chain, taken at the first level under the target.
func simpler(v, n, uv, idx: PackedInt32Array, target: int) -> PackedInt32Array:
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = v
	arrays[Mesh.ARRAY_NORMAL] = n
	arrays[Mesh.ARRAY_TEX_UV] = uv
	arrays[Mesh.ARRAY_INDEX] = idx
	var im := ImporterMesh.new()
	im.add_surface(Mesh.PRIMITIVE_TRIANGLES, arrays)
	im.generate_lods(60.0, 60.0, [])
	var best := idx
	for l in im.get_surface_lod_count(0):
		var level := im.get_surface_lod_indices(0, l)
		if level.size() < best.size():
			best = level
		if best.size() / 3 <= target:
			break
	return best

func material(name: String, files: Array, size: int) -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.resource_name = name
	m.roughness = 0.85
	m.albedo_texture = texture(files[0], size)
	if files.size() > 1:
		m.normal_enabled = true
		m.normal_texture = texture(files[1], size)
	if files.size() > 2:
		var rough := texture(files[2], size / 2)
		var packed: bool = "metallic" in files[2]
		m.roughness = 1.0
		m.roughness_texture = rough
		m.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_GREEN if packed else BaseMaterial3D.TEXTURE_CHANNEL_RED
		if packed:
			m.metallic = 1.0
			m.metallic_texture = rough
			m.metallic_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_BLUE
	return m

func texture(file: String, size: int) -> ImageTexture:
	var img := Image.load_from_file("res://" + file)
	if img.get_width() > size:
		img.resize(size, size * img.get_height() / img.get_width(), Image.INTERPOLATE_LANCZOS)
	return ImageTexture.create_from_image(img)
