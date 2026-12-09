Drop real sound files here to replace the generated ones. No Inspector wiring is needed.

Name each file exactly after the Sfx enum (Assets/Scripts/Juice/JuiceAudio.cs), any Unity audio format:
  Shoot  EnemyShoot  Hit  EnemyDie  ShipHit  ShipExplode  Latch  ConsoleIn  ConsoleOut  Win  Lose  Spawn
  ShieldBlock  ShieldBump  ShieldScrape  ShieldHum  Thruster  Alarm  Aggro  Jump  Land  Charge
e.g. Shoot.wav, ShipHit.ogg. Loops (ShieldHum, Thruster, Alarm) should loop seamlessly.
Mix levels per sound live in JuiceAudio.Mix; an Inspector override on JuiceRoot still wins over these files.
