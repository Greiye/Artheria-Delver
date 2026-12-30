## The machines of an exported building file, for a game: MachineTable writes what this
## reads. Positions are the file's own; put the node that runs them where the building
## goes.
class_name BakedSite
extends MachineSite

const VERSION := 1

## By part: the colour of the floor it hides in.
var floors: Dictionary[int, Color] = {}
var works: MachineWorks  ## in whose space the parts stand; its physics world stops a turret's sight
var mask := 1  ## physics layers that do


## table: the file's "machines". Null when there is nothing this version can run.
static func read(table: Variant) -> BakedSite:
	if not table is Dictionary or JsonText.num(table.get("version")) != VERSION:
		return null
	var site := BakedSite.new()
	var known := {}
	for d: Variant in JsonText.list(table.get("parts")):
		var id := PartShape.id_of(d)
		if id <= 0 or known.has(id) or MachineCatalog.def_of(d) == null or not PartShape.has_bounds(PartShape.saved_bounds(d)):
			continue
		known[id] = true
		site.decor.append(d)
		if JsonText.is_num(d.get("reach")):
			site.reaches[id] = d.reach
		if JsonText.is_num(d.get("swing")):
			site.swings[id] = d.swing
		var carried := MovingLoad.from_rows(d.get("carry"))
		if carried != null:
			site.loads[id] = carried
		if RotationParts.is_part(d.type) and NaturalPower.is_natural(RotationParts.PARTS[d.type].kind):
			site.drives[id] = JsonText.num(d.get("drive", 1.0))  # older files don't say
		if d.type == Steam.BOILER:
			site.heats[id] = LogicSim._flag(d, "hot")
		if d.get("floor") is String:
			site.floors[id] = Color.from_string(d.floor, Color.GRAY)
	for e: Variant in JsonText.list(table.get("links")):
		if e is Array and e.size() >= 2 and JsonText.is_num(e[0]) and JsonText.is_num(e[1]) \
				and known.has(int(e[0])) and known.has(int(e[1])):
			site.links.append(LogicLink.new(int(e[0]), int(e[1]), JsonText.text(e[2]) if e.size() > 2 else ""))
	return site if not site.decor.is_empty() else null


## A crate that hangs or stands starts inside its own body, which the ray ignores.
func fall(from: Vector3, reach: float) -> float:
	if works == null or not works.is_inside_tree():
		return super(from, reach)
	return clear_way(from, Vector3.DOWN, reach)


## What a turret sees past, at this moment: shut doors block it too, bodies don't.
func clear_way(from: Vector3, dir: Vector3, reach: float) -> float:
	if works == null or not works.is_inside_tree():
		return reach
	var a := works.to_global(from)
	var ray := PhysicsRayQueryParameters3D.create(a, works.to_global(from + dir * reach), mask)
	var bodies: Array[RID] = []
	for id in works.bodies:
		var body := instance_from_id(id) as CollisionObject3D
		if body != null:
			bodies.append(body.get_rid())
	ray.exclude = bodies
	var hit := works.get_world_3d().direct_space_state.intersect_ray(ray)
	return reach if hit.is_empty() else a.distance_to(hit.position)
