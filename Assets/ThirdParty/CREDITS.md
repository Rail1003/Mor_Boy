# Сторонние ассеты (архив «для мехатронки»)

| Папка | Что | Автор | Лицензия | Где используется |
|---|---|---|---|---|
| `MorskoyBoy/Models/Aliens` | Ultimate Spaceships — 11 кораблей, по 5 цветов | Quaternius | CC0 | инопланетные корабли и босс («Собрать инопланетные корабли») |
| `ThirdParty/Kenney/SmokeParticles` | кадры взрыва, дыма, вспышки, всплеска | Kenney | CC0 | атласы эффектов («Собрать эффекты») |
| `ThirdParty/Kenney/ParticlePack` | текстуры частиц (огонь, искры, дульное пламя, кольца…) | Kenney | CC0 | огонь, искры, дульное пламя, пена всплеска |
| `ThirdParty/Kenney/CrosshairPack` | 200 перекрестий в 4 стилях (2×) | Kenney | CC0 | прицел — `Glow/crosshair-007.png` |
| `ThirdParty/Kenney/BlasterKit` | модели бластеров (FBX) | Kenney | CC0 | пока не используется |
| `MorskoyBoy/Resources/Audio/NavalBattle` | залпы, взрывы, всплески, ход корабля (ogg) | Iwan Gabovitch (qubodup) | CC0 | звуки (`Sfx`) |
| `ThirdParty/ParticleSystemVFXVol1` | 5 систем частиц и шейдер Taproot/VFX Particle | Taproot | лицензия в архиве не указана | шейдер всех эффектов; ImpactBurst, TorchFire, SparkleBurst вложены в эффекты |
| `MorskoyBoy/Resources/Fx/Portal_Blue.mp4`, `Portal_Green.mp4` | Magic Portal Loop 01 / 02 – Front, 1K MP4 | Ammar Khan, CGHEVEN (cgheven.com) | бесплатная лицензия CGHEVEN: можно в коммерческой игре, исходные файлы выкладывать нельзя — поэтому они в `.gitignore` | порталы пришельцев (`AlienPortal`) |
| `MorskoyBoy/Resources/Fonts` | IBM Plex Mono Medium / SemiBold (TTF) | IBM, Bold Monday | SIL Open Font License 1.1 (`OFL.txt` рядом) | шрифт всех экранов и надписей мостика (`UiKit`) |
| `Plugins/4DOF` | Unity-плагин 4DOF 1.0.0, телеметрия в общую память X-DOF | пакет `com.tvp.4dof` из «Плагин 4DoF.zip» | лицензия в архиве не указана | вывод платформы (`PlatformAdapter`) |
| `Plugins/MOZA` | Unity-плагин MOZA 1.0.0 и библиотеки MOZA SDK | пакет `com.tvp.moza` из «Плагин 4DoF.zip» | лицензия в архиве не указана | ввод руля Windows через Pit House (`ShipInput`) |
| `Plugins/Futurift` | плагин Futurift V2 из «Плагины мехатронный VR» | Futurift | лицензия в архиве не указана | прежний вывод, в сцене Battle не используется |

Kenney и Quaternius просят (не требуют) упоминания в титрах. Из архива не взяты дубликаты форматов
(OBJ, glTF, WAV, перекрестия 1×) и исходники `.blend` — их Unity стал бы открывать через Blender.
