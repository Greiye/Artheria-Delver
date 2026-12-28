# parkour_sports — module contract

Basketball: a ball, a hoop, a player class with its own buttons, and someone
to pass to. Graph rules: [../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `Basketball` (RigidBody3D): `Take`, `Carry`, `PassTo`, `Shoot`, `Drop`.
  Bounces by the physics engine; `Bounced(at, hard, on)` is for sounds.
- `Hoop` (Node3D): stands under the ring, court on its -Z side. `Watch(ball)`
  once, then `Swished`.
- `BasketballKit` (ClassKit): give it `Ball`, `Hoop`, `Mate`, and `Front` (the
  way the model faces). It never moves the body. Each frame it raises `Driven`,
  and the host applies `Drive`, `Airborne`, `Clip`/`ClipAt`, `Twist`, `Squares`.
- `BallHands` (Node): both arms and the ball in hand, through `HandIK`. Add it
  after everything else that writes to the same `HandIK`.
- `Passer` (CharacterBody3D): catches, passes back, fetches the ball.
- `BasketballKit.Rules`: `ManualDribble`, `HoopCamera`.
- `ShotMath`, `PassMath`: the numbers, without a scene.

Clips the model needs: `ball_jump_shot`, `ball_layup`, `two_hand_shove`,
`jump_air`; the passer `idle`, `walk`, `jog`, `shove`.

## Dependencies

May reference `ParkourClasses`, `ParkourMovement`, `ParkourWeapons`
(`IDamageable` only). No `demo/` types. Nothing references this module but
the host, so a game without sports can leave the folder out.

Physics layers: the ball is on 9, the ring on 10; the board is also on 1.

## How a shot works

Holding the button runs the jump shot. Let go within `ShotMath.Window` of
0.50 s and the launch is exact; earlier is short, later is long, and the ball
then does what it does off the ring. The window narrows with distance and is
gone 4 m past `ShotMath.Range`, which follows Strength.

## Test

`tests/basketball_test.tscn` headless: the arcs, real shots from five spots,
layup, dunk, passes, dribble moves, both dribbling modes, the class swap.
Still manual: the feel of the timing.
