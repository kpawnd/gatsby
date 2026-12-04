# Cuphead mechanics

Reference notes for the Windows game build studied by Gatsby (Cuphead 1.3.4, GOG). This page describes game behavior; the [README](README.md#boss-coverage) tracks verified clears.

## Timing and damage

- Unity physics runs at 60 ticks per second. Some attacks advance in `FixedUpdate`; others advance once per rendered frame or through animation events.
- Enemy tags alone do not define hazards. `AbstractCollidableObject` dispatches player collisions to `OnCollisionPlayer`, and some child colliders forward contact to a parent. A collider can be disabled during a visible warning and enabled when the attack starts.
- With no health modifier, Cuphead starts with 3 HP. A hit grants about 2 seconds of invulnerability. Falling into a pit costs one HP and knocks Cuphead back up (`LevelPit`).

## Ground movement and parries

| Mechanic | Game behavior |
| --- | --- |
| Run | About 490 units per second. |
| Jump | Starts on a fresh press. Holding the button extends the rise; releasing early gives a short hop. |
| Fall | Gravity increases downward speed up to about 1,620 units per second. |
| Dash | About 1,100 units per second. A dash follows the facing at its start, cuts short a held jump, and holds height after the first tick. An air dash becomes available again on landing. |
| Duck | Holding down while grounded lowers the hitbox. Down plus left or right turns Cuphead without walking. |
| Aim lock | Holds Cuphead in place while the stick changes firing direction. Without aim lock, holding up while running aims diagonally. |
| Platforms | One-way platforms can be jumped through from below. They carry players standing on them, and down plus jump drops through platforms that allow it. |
| Parry | A fresh jump press in the air opens a roughly 0.2-second window. A successful pink-object parry bounces Cuphead and can fill the super meter or activate a switch. Landing or a successful parry restores availability. |

The game handles dash input before walking updates facing. It also suppresses normal shooting during a dash or hit reaction. EX and super animations can briefly lock movement.

## Flight and camera

- `PlanePlayerMotor` moves a target point from stick input. The visible plane follows that point with smoothing and the target point is clamped to arena bounds.
- Shrinking changes speed and hitbox size. Diagonal movement scales down both axes. Cala Maria's stone effect pauses normal movement.
- On rotating stages, `PlayerInput` can rotate controller directions with the camera. Near a 180° rotation the game inverts the axes even when camera-relative controls are disabled.

## Shots and hitboxes

- Ground shots use eight directions and different muzzle positions for standing, running, ducking, and jumping. The Peashooter cycles through small vertical offsets, so some shots can clip a target even when the nominal shot line misses.
- `BasicProjectile` usually moves along its facing and can accumulate downward gravity. Scripted projectiles can instead turn, bounce, home, or split. Pink shots can be parried; bosses and boss parts can become invulnerable during transitions.
- `Level.timeline` tracks boss progress, including encounters with multiple targets. A visible body is not necessarily the current damageable target.

## Arena and attack mechanics

| Encounter | Game behavior |
| --- | --- |
| The Root Pack | Potato, onion, then carrot. The potato mixes parryable worms into its ground shots; the onion emerges from the floor before attacking. |
| Goopy Le Grande | Low and high jumps have different trajectories. Goopy can turn at a wall during ascent; the final phase attacks with a tombstone. |
| Ribby and Croaks | The slot machine is invulnerable while waiting. Parrying its pink handle starts a reel spin and opens a damage window during the resulting attack. |
| Beppi the Clown | The bumper car pauses before charging. The coaster first passes in the background, then returns to the foreground with active collisions and platforms. |
| Grim Matchstick | Clouds move across the arena and disappear outside its bounds. The tail locks onto the player's horizontal position at attack start, rises in two stages, then retracts. Fire marchers pick a launch trajectory during their crouch. |
| Rumor Honeybottoms | The arena scrolls upward and platforms drop out below it. Triangles fade in before flying toward the player. |
| Captain Brineybeard | Cuphead's deck ends before the boss's ship. A duck can clear the ship's beam, but the falling barrel can hit a ducking player. |
| Werner Werman | Cherry bombs split into two ground-level projectiles. The moving cart pushes players sideways if they try to pass beneath it. The flamethrower changes height with the cart, and the cat's paw slams repeatedly while advancing. |
| Dr. Kahl's Robot | The antenna laser aims, shows a warning, then becomes damaging. Destroying the hatch changes its attack to homing bombs. The flying head crosses at different heights before the final gem and moving-wall attacks. |
| Phantom Express | The handcar has three positions. Pink handles move it one position at a time. Falling skulls and pumpkins can activate the handles as well as player parries. |
| King Dice | Parrying the spinning die selects a roll to move the marker. Board tiles can trigger a miniboss, grant a heart, or send the player back to the start. Lives carry between fights on the board. |
| The Devil | The clap closes from both sides along the floor. The spider places its drops relative to the player, and its landing hitbox differs from the falling body. |
| The Howling Aces | Laser warnings precede damage. The final phase rotates the camera while the deck tilts and changes height, affecting controls and landings. |

Engine names such as `LevelPlayerMotor`, `PlanePlayerMotor`, `DragonLevelTail`, and `TrainLevelPlatform` can be checked against the game DLL with [`tools/ildump`](tools/ildump/).
