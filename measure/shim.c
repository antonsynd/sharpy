// LD_PRELOAD: the runtime seeds its string hashes from /dev/urandom and lrand48; make both the same in every process.
#define _GNU_SOURCE
#include <dlfcn.h>
#include <fcntl.h>
#include <stdarg.h>
#include <string.h>
#include <sys/random.h>
#include <time.h>
#include <stdlib.h>
static const char *p(const char *f){ return f && !strcmp(f,"/dev/urandom") ? "/dev/zero" : f; }
#define O(n) int n(const char *f,int g,...){ va_list a; va_start(a,g); int m=va_arg(a,int); va_end(a); \
  static int (*r)(const char*,int,...); if(!r) r=dlsym(RTLD_NEXT,#n); return r(p(f),g,m); }
O(open) O(open64)
ssize_t getrandom(void *b,size_t n,unsigned f){ memset(b,0x5a,n); return n; }
void arc4random_buf(void *b,size_t n){ memset(b,0x5a,n); }
void srand48(long s){ static void (*r)(long); if(!r) r=dlsym(RTLD_NEXT,"srand48"); r(1); }
