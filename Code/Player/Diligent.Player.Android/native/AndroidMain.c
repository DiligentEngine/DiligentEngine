// The Android player's native entry. SDL's Java activity loads libmain.so (the game's player compiled
// ahead of time into one shared library, SDL and the native libraries linked in), finds SDL_main in it
// by name and calls it, which hands the activity's arguments to the managed entry, DiligentMain (the
// generated player's, which AndroidPlayerMain.Enter serves). No SDL header is needed for that, so a
// build from the package compiles this file alone.
// stdout and stderr go nowhere in an app, so each is piped to logcat (tag "Diligent") first, stderr
// at error priority: the player's log and every Console line arrive there, a line per entry.
#include <android/log.h>
#include <pthread.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>

extern int DiligentMain(int argc, char** argv);

typedef struct
{
    int fd;
    int priority;
} Forward;

static Forward sOut = {-1, ANDROID_LOG_INFO};
static Forward sErr = {-1, ANDROID_LOG_ERROR};

// Reads whole lines (a log line written in pieces still arrives as one entry, or as several when it
// is longer than the buffer) and drops the newline, which logcat adds itself.
static void* ForwardToLogcat(void* argument)
{
    const Forward* forward = (const Forward*)argument;
    char line[2048];
    FILE* in = fdopen(forward->fd, "r");
    while ((in != NULL) && (fgets(line, sizeof(line), in) != NULL))
    {
        size_t n = strlen(line);
        while ((n > 0) && ((line[n - 1] == '\n') || (line[n - 1] == '\r')))
            line[--n] = '\0';
        if (n > 0)
            __android_log_write(forward->priority, "Diligent", line);
    }
    return NULL;
}

// Points `target` (stdout or stderr) at a pipe that a thread of its own empties into logcat.
static void Redirect(int target, Forward* forward)
{
    int ends[2];
    if (pipe(ends) != 0)
        return;
    dup2(ends[1], target);
    close(ends[1]);
    forward->fd = ends[0];
    pthread_t thread;
    if (pthread_create(&thread, NULL, ForwardToLogcat, forward) == 0)
        pthread_detach(thread);
}

__attribute__((visibility("default"))) int SDL_main(int argc, char* argv[])
{
    setvbuf(stdout, NULL, _IOLBF, 0);
    setvbuf(stderr, NULL, _IONBF, 0);
    Redirect(STDOUT_FILENO, &sOut);
    Redirect(STDERR_FILENO, &sErr);
    return DiligentMain(argc, argv);
}
