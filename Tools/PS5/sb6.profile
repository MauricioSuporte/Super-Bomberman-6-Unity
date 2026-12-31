; Super Bomberman 6 on PS5. The app writes this to /data/super-bomberman-6/profiles
; at every start, with the game's folder in place of the mark. Edit it here.
[application]
id = sb6
name = Super Bomberman 6
executable = @GAME@\Super Bomberman 6.exe
working_directory = @GAME@
arguments = -force-d3d11 -screen-fullscreen 1 -screen-width 1920 -screen-height 1080
dll_overrides = d3d8,d3d9,d3d10core,d3d11,dxgi=n
prefix = sb6
runtime = wine-wow64
architecture = pe64
graphics = dxvk

[display]
desktop = 1920x1080
show_fps = false

[input]
mode = xinput

[audio]
microphone = off

[runtime]
version = 2
