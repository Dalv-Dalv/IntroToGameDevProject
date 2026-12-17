Drop real sound files here to replace the generated ones. No Inspector wiring is needed.

Name each file exactly after the Sfx enum (Assets/Scripts/Juice/JuiceAudio.cs), any Unity audio format:
  Shoot  EnemyShoot  Hit  EnemyDie  ShipHit  ShipExplode  Latch  ConsoleIn  ConsoleOut  Win  Lose  Spawn
  ShieldBlock  ShieldBump  ShieldScrape  ShieldHum  Thruster  Alarm  Aggro  Jump  Land  Charge
  Boost          Hydro-Boost surge at the steering console
  BoostReady     soft chime when the boost has recharged
  ShieldPulse    Hydro-Pulse blast at the shield console
  ShieldReflect  crystal ping when the pulse bounces an enemy shot back
  BeaconCharge   hum while the ship charges a beacon (the pitch rises with the charge)
  BeaconLit      chime when a beacon lights up
  ExitOpen       the exit unlocks after the last objective
  Ambience       quiet deep-ocean bed in gameplay scenes (volume: JuiceRoot > JuiceCoordinator > Ambience Volume)
e.g. Shoot.wav, ShipHit.ogg. Optional variants, picked at random: Shoot2.wav, Shoot3.wav (any sound can have them). Loops (ShieldHum, Thruster, Alarm, Ambience, BeaconCharge) should loop seamlessly.
Mix levels per sound live in JuiceAudio.Mix; an Inspector override on JuiceRoot still wins over these files.
