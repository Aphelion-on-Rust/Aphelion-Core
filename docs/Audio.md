# Audio (`Aphelion.Audio`)

## Playing sounds
```csharp
var clip = AudioClip.Load("jump.wav");            // WAV: PCM 8/16/24/32-bit or float, mono/stereo
Sound.PlayOneShot(clip, volume: 0.8f, pitch: 1.1f);           // fire and forget (group "Sfx")
Sound.PlayOneShot(boom, position: enemy.Transform.WorldPosition);   // 3D: clip must be MONO

var music = entity.AddComponent<AudioSource>();
music.Clip = song; music.Loop = true; music.Group = "Music"; music.Volume = 0.6f;
music.Play();   // Pause(), Resume(), Stop(), IsPlaying
```
`AudioSource.Spatial = true` makes it positional (mono clips only); add an `AudioListener` to the camera or player (falls back to the main camera). Spatial sounds use distance attenuation (`MinDistance` full volume, `MaxDistance` cutoff).

## Volumes
`Sound.MasterVolume`, `Sound.SetGroupVolume("Music", 0.5f)`. Groups are free-form strings ("Sfx" and "Music" exist by default).

## No audio files? Generate them
`Sfx.Coin() / Jump() / Hit() / Click() / Explosion() / PowerUp()` and `Sfx.Tone(freq, seconds, Wave.Square, volume, slideToFreq)`, `Sfx.Concat(...)`. Create clips once and reuse them (the backend caches one GPU/driver buffer per clip). Export with `File.WriteAllBytes("x.wav", clip.ToWav())`.

## Backends
`Sound.Backend` is an `IAudioBackend`. `AphelionApp.Run` and `aphelion dev` use **OpenAL Soft** (via Silk.NET) and fall back to the silent `NullAudioBackend` if no device is found. Headless games and tests use the null backend, which also exposes counters (`ActiveVoices`, `VoicesCreated`) for assertions.

## Limits (0.0.3)
WAV only (OGG/MP3 decoding is planned), no streaming (clips are fully decoded in memory, so keep music short or compressed later), no filters/reverb, no mixer snapshots.
