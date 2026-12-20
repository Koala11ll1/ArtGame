# Cuts the downloaded "Medieval Castle" (Castle.fbx + its textures) into the three pieces the game puts on its own
# layout: a corner tower, the keep and the gatehouse. One surface per source material, metres, standing on the origin.
# Put the .fbx and textures next to this script in an empty folder with an empty project.godot, then:
#   godot --headless --path DIR --import
#   godot --headless --path DIR -s castle.gd -- ABSOLUTE/game/assets/props
extends SceneTree

func _init():
	var out: String = OS.get_cmdline_user_args()[0]
	var scene: Node = load("res://Castle.fbx").instantiate()
	var parts := {}
	collect(scene, Transform3D(), parts)
	# name: [source parts, scale, keeps only the front left quarter of them, the point of the model that lands on the origin]
	# The tower's origin is its own middle; the keep's is the middle of the donjon; the gate's is the line of the wall.
	# The model's corner towers are only shells where they meet its walls: the front gate tower is whole all round
	piece(out, "castle_tower", parts, ["Front_Bastions"], Vector3(1, 1, 1), true, null)
	piece(out, "castle_keep", parts, ["BaseCastle", "BaseCastleUp", "BaseCastle_001", "BackLeftBastions", "BackRgihtBastions", "FrontLeftBastion", "FrontRightBastions"],
		Vector3(0.31, 0.31, 0.31), false, Vector3(0, 0, -63.14))
	piece(out, "castle_gate", parts, ["Front_Bastions", "Front_Rampart", "FrontDoor_01", "FrontDoor_02", "FrontDoor_03", "FrontWoodDoor_L", "FrontWoodDoor_R", "FrontEnv_", "FontCannonBall"],
		Vector3(0.38, 0.6, 0.3), false, Vector3(0, 0, 4.1))
	quit()

func collect(n: Node, t: Transform3D, parts: Dictionary):
	if n is Node3D:
		t = t * n.transform
	if n is MeshInstance3D:
		parts[String(n.name)] = [n.mesh, t]
	for c in n.get_children():
		collect(c, t, parts)

func piece(out: String, name: String, parts: Dictionary, wanted: Array, scale: Vector3, quarter: bool, origin):
	var by_material := {}
	var crown := AABB()
	if quarter: # the front left tower gives its middle and radius
		var first := true
		var mesh: Mesh = parts[wanted[0]][0]
		var t: Transform3D = parts[wanted[0]][1]
		for s in mesh.get_surface_count():
			for v in mesh.surface_get_arrays(s)[Mesh.ARRAY_VERTEX]:
				var p: Vector3 = t * v
				if p.x < 0 and p.z > 9.42:
					crown = AABB(p, Vector3.ZERO) if first else crown.expand(p)
					first = false
	var mid2 := Vector2(crown.get_center().x, crown.get_center().z)
	var reach := maxf(crown.size.x, crown.size.z) / 2 + 0.3
	for part in wanted:
		var mesh: Mesh = parts[part][0]
		var t: Transform3D = parts[part][1]
		var turn := t.basis.inverse().transposed()
		for s in mesh.get_surface_count():
			var mat: String = mesh.surface_get_material(s).resource_name
			if not by_material.has(mat):
				by_material[mat] = [PackedVector3Array(), PackedVector3Array(), PackedVector2Array()]
			var to: Array = by_material[mat]
			var a := mesh.surface_get_arrays(s)
			var index = a[Mesh.ARRAY_INDEX]
			var count: int = index.size() if index else a[Mesh.ARRAY_VERTEX].size()
			for k in range(0, count, 3):
				var tri := [k, k + 1, k + 2]
				if index:
					tri = [index[k], index[k + 1], index[k + 2]]
				var outside := false
				for i in tri:
					var p: Vector3 = t * a[Mesh.ARRAY_VERTEX][i]
					outside = outside or (quarter and Vector2(p.x, p.z).distance_to(mid2) > reach)
				if outside:
					continue
				for i in tri:
					to[0].append(t * a[Mesh.ARRAY_VERTEX][i])
					to[1].append((turn * a[Mesh.ARRAY_NORMAL][i]).normalized())
					to[2].append(a[Mesh.ARRAY_TEX_UV][i])
	if quarter:
		# One corner tower: stand it on its own middle, 8.8 m across and 13 m tall like the walls expect
		var box := AABB()
		var first := true
		for m in by_material:
			for p in by_material[m][0]:
				box = AABB(p, Vector3.ZERO) if first else box.expand(p)
				first = false
		origin = Vector3(box.get_center().x, 0, box.get_center().z)
		scale = Vector3(8.8 / box.size.x, 13.0 / box.size.y, 8.8 / box.size.z)
	var out_mesh := ArrayMesh.new()
	for m in by_material:
		var v: PackedVector3Array = by_material[m][0]
		var n: PackedVector3Array = by_material[m][1]
		for i in v.size():
			v[i] = (v[i] - origin) * scale
			n[i] = (n[i] / scale).normalized()
		var st := SurfaceTool.new()
		st.begin(Mesh.PRIMITIVE_TRIANGLES)
		for i in v.size():
			st.set_normal(n[i])
			st.set_uv(by_material[m][2][i])
			st.add_vertex(v[i])
		st.index()
		st.set_material(material(m))
		st.commit(out_mesh)
	var node := MeshInstance3D.new()
	node.name = name
	node.mesh = out_mesh
	var doc := GLTFDocument.new()
	doc.image_format = "JPEG"
	doc.lossy_quality = 0.82
	var state := GLTFState.new()
	var err := doc.append_from_scene(node, state)
	if err == OK:
		err = doc.write_to_filesystem(state, out.path_join(name + ".glb"))
	var tris := 0
	for s in out_mesh.get_surface_count():
		tris += out_mesh.surface_get_array_index_len(s) / 3
	print(name, " tris=", tris, " box=", out_mesh.get_aabb(), " materials=", by_material.keys(), " err=", err)

var cache := {}

func material(name: String) -> StandardMaterial3D:
	if cache.has(name):
		return cache[name]
	var m := StandardMaterial3D.new()
	m.resource_name = "castle_" + name
	var albedo := texture(name + "_baseColor", 1024)
	if albedo:
		m.albedo_texture = albedo
	var orm := texture(name + "_occlusionRoughnessMetallic", 512)
	if orm:
		m.roughness_texture = orm
		m.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_GREEN
		m.metallic = 1.0
		m.metallic_texture = orm
		m.metallic_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_BLUE
	cache[name] = m
	return m

func texture(file: String, size: int) -> ImageTexture:
	for ext in [".jpg", ".jpeg", ".png"]:
		if FileAccess.file_exists("res://" + file + ext):
			var img := Image.load_from_file("res://" + file + ext)
			if img.get_width() > size:
				img.resize(size, size * img.get_height() / img.get_width(), Image.INTERPOLATE_LANCZOS)
			return ImageTexture.create_from_image(img)
	print("no texture ", file)
	return null
