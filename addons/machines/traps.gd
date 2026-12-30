## Traps and hidden triggers: what each does, how far it reaches and what it hurts.
## Architect only shows this and counts hits in Play; a game decides what a hit does.
class_name Traps

## harm: fire, acid, pierce, crush, slash or shock, as for liquids. hit: health per
## strike; damage: health a second instead. warn: seconds between trigger and strike.
## hold: seconds a strike lasts. box: the danger zone in the part's own space, +z in
## front; reach: how far the zone runs on along +z until something is in the way.
const TABLE := {
	"trap_spikes": {harm = "pierce", hit = 35.0, warn = 0.3, hold = 1.0, box = AABB(Vector3(-0.5, 0, -0.5), Vector3(1, 0.7, 1))},
	"trap_darts": {harm = "pierce", hit = 15.0, warn = 0.1, hold = 0.25, reach = 12.0,
		box = AABB(Vector3(-0.1, 0.05, 0.1), Vector3(0.2, 0.2, 0))},
	"trap_flame": {harm = "fire", damage = 30.0, warn = 0.4, hold = 1.5, reach = 3.0,
		box = AABB(Vector3(-0.3, -0.15, 0.1), Vector3(0.6, 0.6, 0))},
}
## Driven by a shaft instead of a signal, see MechTraps. reach: how far the head goes.
const MECHANICAL := {
	"mech_saw": {harm = "slash", damage = 40.0},
	"mech_blade": {harm = "slash", hit = 40.0, reach = 3.5},
	"mech_crusher": {harm = "crush", hit = 60.0, reach = 3.0},
	"mech_ram": {harm = "crush", damage = 60.0, reach = 3.0},
	"mech_boulder": {harm = "crush", hit = 80.0, reach = 20.0},
}
## Run on electric power, see ElectricSim and Turret.
const ELECTRICAL := {
	"trap_shock": {harm = "shock", damage = 25.0, box = AABB(Vector3(-0.5, 0, -0.5), Vector3(1, 0.2, 1))},
	"trap_turret": {harm = "pierce", hit = 10.0, reach = 9.0},
}
const WIRE := AABB(Vector3(-0.03, 0.03, 0.06), Vector3(0.06, 0.06, 0))
const WIRE_REACH := 6.0
const BODY_RADIUS := 0.28
const BODY_HEIGHT := 1.7


static func is_trap(type: String) -> bool:
	return TABLE.has(type)


static func row_of(type: String) -> Dictionary:
	return TABLE[type] if TABLE.has(type) else MECHANICAL.get(type, ELECTRICAL.get(type, {}))


## Health a strike takes, or a second in it, before "hurt" sets another; 0 = no trap.
static func standard_hurt(type: String) -> float:
	var row := row_of(type)
	return row.get("hit", row.get("damage", 0.0))


static func hurt_of(decor: Dictionary) -> float:
	var own := JsonText.num(decor.get("hurt"))
	return own if own > 0 else standard_hurt(decor.type)


## A shock floor's box, or all a turret can reach: half a disc in front of it.
static func electric_zone(decor: Dictionary) -> AABB:
	if decor.type == "trap_shock":
		return MachineCatalog.frame(decor) * (ELECTRICAL.trap_shock.box as AABB)
	var at := PartShape.place(PartShape.pos_of(decor), PartShape.yaw_of(decor))
	if MachineCatalog.face_of(decor) == "ceiling":  # it looks down
		at.origin.y -= 1.7
	var far: float = ELECTRICAL.trap_turret.reach
	return at * AABB(Vector3(-far, 0, 0), Vector3(far * 2, 1.7, far))


## Everything a mechanical trap's head passes through.
static func mech_zone(s: RotationParts.Shape, reach: float, swing := MechTraps.SWING) -> AABB:
	const Kind := RotationParts.Kind
	var side := MechTraps.across(s)
	var along := RotationParts.axis_vector(s.axis)
	var half: Vector3
	var at := s.centre
	match s.kind:
		Kind.SAW:
			half = (Vector3.ONE - along) * 0.5 + along * 0.08
		Kind.BLADE:
			var low := reach + MechTraps.BLADE.y / 2
			at.y -= low / 2
			half = side * (sin(swing) * reach + 0.3) + Vector3.UP * low / 2 + along * 0.1
		Kind.CRUSHER:
			at.y -= 0.5 + reach / 2
			half = Vector3(MechTraps.PRESS, reach, MechTraps.PRESS) / 2
		Kind.RAM:
			at += s.dir * (0.25 + reach / 2)
			half = (side + Vector3.UP) * MechTraps.SLAB / 2 + along * reach / 2
		_:
			at += s.dir * reach / 2 + Vector3.DOWN * 0.1
			half = Vector3.ONE * MechTraps.BOULDER_RADIUS + along * reach / 2
	return AABB(at - half, half * 2)


## Where the part hurts, or where a tripwire's wire runs, in the world. Meant for
## parts turned by quarters. NONE for any other part.
static func zone(world: MachineSite, decor: Dictionary) -> AABB:
	var wire: bool = decor.type == "logic_tripwire"
	if not wire and not TABLE.has(decor.type):
		return PartShape.NONE
	var box: AABB = WIRE if wire else TABLE[decor.type].box
	var reach: float = WIRE_REACH if wire else TABLE[decor.type].get("reach", 0.0)
	var at := MachineCatalog.frame(decor)
	if reach > 0:
		var from := at * Vector3(box.get_center().x, box.get_center().y, box.position.z)
		box.size.z = world.reaches.get(PartShape.id_of(decor), -1.0)
		if box.size.z < 0:
			box.size.z = world.clear_way(from, at.basis.z, reach)
	return at * box


## How far a zone runs along the front of its part.
static func length_of(decor: Dictionary, box: AABB) -> float:
	return box.size[MachineCatalog.frame(decor).basis.z.abs().max_axis_index()]


## Does a body standing at feet touch this zone?
static func touches(box: AABB, feet: Vector3) -> bool:
	return PartShape.has_bounds(box) \
			and feet.y < box.end.y and feet.y + BODY_HEIGHT > box.position.y \
			and feet.x > box.position.x - BODY_RADIUS and feet.x < box.end.x + BODY_RADIUS \
			and feet.z > box.position.z - BODY_RADIUS and feet.z < box.end.z + BODY_RADIUS


## Every trap as plain numbers, in the format liquids use for their hazards:
## {id, kind, harm, hit or damage, warn, hold, rearm (0 = once), min, max}. A
## mechanical trap has driven = true in place of the times, and the box is all its
## head can reach. An electrical one has powered = true.
static func hazards(world: MachineSite) -> Array:
	var out := []
	for d: Variant in world.decor:
		var type := PartShape.type_of(d)
		if not TABLE.has(type):
			continue
		var row: Dictionary = TABLE[type]
		var box := zone(world, d)
		var h := {"id": PartShape.id_of(d), "kind": type, "harm": row.harm, "warn": row.warn, "hold": row.hold,
				"rearm": rearm_of(d), "min": _row(box.position), "max": _row(box.end)}
		var how := "hit" if row.has("hit") else "damage"
		h[how] = hurt_of(d)
		out.append(h)
	for d: Variant in world.decor:
		var row: Dictionary = ELECTRICAL.get(PartShape.type_of(d), {})
		if row.is_empty():
			continue
		var box := electric_zone(d)
		var h := {"id": PartShape.id_of(d), "kind": d.type, "harm": row.harm, "powered": true, "min": _row(box.position), "max": _row(box.end)}
		var how := "hit" if row.has("hit") else "damage"
		h[how] = hurt_of(d)
		out.append(h)
	var hurts := {}
	for d: Variant in world.decor:
		if MECHANICAL.has(PartShape.type_of(d)):
			hurts[PartShape.id_of(d)] = hurt_of(d)
	for t in MechTraps.new(RotationSim.new(world.decor, world.links), world).traps:
		var row: Dictionary = MECHANICAL[t.type]
		var box := MechTraps.swept(t)
		var h := {"id": t.id, "kind": t.type, "harm": row.harm, "driven": true, "min": _row(box.position), "max": _row(box.end)}
		var how := "hit" if row.has("hit") else "damage"
		h[how] = hurts[t.id]
		out.append(h)
	return out


static func _row(v: Vector3) -> Array:
	return [JsonText.r4(v.x), JsonText.r4(v.y), JsonText.r4(v.z)]


## Seconds from a strike until the trap is ready again; 0 = not without a reset, which
## is saved as time -1.
static func rearm_of(decor: Dictionary) -> float:
	var time := JsonText.num(decor.get("time"))
	return maxf(time, 0) if time != 0 else MachineCatalog.parts[decor.type].time
