#include "pw_app_seed.h"
#include "pw_game_profile.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>
static int prepared; static void prep(void){prepared++;}
#define CHECK(x) do{ if(!(x)){printf("FAIL line %d: %s [%s]\n",__LINE__,#x,e);return 1;} }while(0)
int main(int c,char**v){ (void)c; char e[256]="",p[600]; struct stat st;
 PwAppSeed s={v[1],"/nonexistent",v[2],"sb6","Super Bomberman 6.exe",prep};
 /* interrupted copy: prefix without marker starts over */
 snprintf(p,600,"%s/prefixes",v[2]); mkdir(v[2],0777); mkdir(p,0777); snprintf(p,600,"%s/prefixes/sb6",v[2]); mkdir(p,0777);
 snprintf(p,600,"%s/prefixes/sb6/system.reg",v[2]); FILE*f=fopen(p,"w"); fputs("partial",f); fclose(f);
 CHECK(pw_app_seed(&s,e,256)==1); CHECK(prepared==1);
 CHECK(stat(p,&st)==0 && st.st_size>1000000);
 /* the player's changes survive the next start */
 snprintf(p,600,"%s/prefixes/sb6/user.reg",v[2]); f=fopen(p,"w"); fputs("player",f); fclose(f);
 CHECK(pw_app_seed(&s,e,256)==0); CHECK(prepared==1); stat(p,&st); CHECK(st.st_size==6);
 /* the title's own parser takes the profile */
 snprintf(p,600,"%s/profiles/sb6.profile",v[2]); f=fopen(p,"r"); CHECK(f); static char b[16384]; size_t n=fread(b,1,sizeof b,f); fclose(f);
 static PwGameProfile g; int r=pw_game_profile_parse((const uint8_t*)b,n,&g);
 printf("parse=%d exe=%s cwd=%s args=%s ver=%d mode=%d\n",r,g.app.executable,g.app.working_directory,g.app.arguments,pw_game_profile_version(&g),g.input.mode); CHECK(r==0);
 CHECK(!strstr(b,"@GAME@"));
 /* without the overrides Wine loads its own D3D11, which cannot start on the PS5 */
 CHECK(strstr(g.app.dll_overrides,"d3d11") && strstr(g.app.dll_overrides,"dxgi"));
 /* installed folder wins; missing game is refused */
 s.installed=v[1]; s.app0=v[1]; CHECK(pw_app_seed(&s,e,256)==0);
 s.executable="none.exe"; CHECK(pw_app_seed(&s,e,256)==-1); printf("refusal: %s\n",e);
 puts("PASS"); return 0; }
