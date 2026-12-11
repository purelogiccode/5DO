/*
 * Minimal org.freedesktop.ScreenSaver inhibitor for the Flatpak sandbox.
 *
 * The inhibitor is tied to this process's D-Bus connection. The helper prints the
 * cookie and then waits for stdin; when the parent closes stdin or sends a line, it
 * releases the inhibitor and exits. This is the same protocol as the host-side Python
 * helper in src/FiveDo.Host/DisplaySleep.cs.
 *
 * Build inside the Flatpak SDK:
 *   gcc -O2 -Wall -Wextra -o 5do-display-inhibit display-sleep-inhibit.c \
 *       $(pkg-config --cflags --libs dbus-1)
 */
#include <dbus/dbus.h>
#include <stdio.h>

static DBusMessage *call_screensaver(
    DBusConnection *connection,
    const char *method)
{
    return dbus_message_new_method_call(
        "org.freedesktop.ScreenSaver",
        "/org/freedesktop/ScreenSaver",
        "org.freedesktop.ScreenSaver",
        method);
}

int main(void)
{
    DBusError error;
    dbus_error_init(&error);

    DBusConnection *connection = dbus_bus_get_private(DBUS_BUS_SESSION, &error);
    if (connection == NULL)
    {
        fprintf(stderr, "5do-display-inhibit: session bus unavailable: %s\n",
            error.message != NULL ? error.message : "unknown error");
        dbus_error_free(&error);
        return 1;
    }

    DBusMessage *inhibit = call_screensaver(connection, "Inhibit");
    if (inhibit == NULL)
    {
        fprintf(stderr, "5do-display-inhibit: could not build Inhibit call\n");
        dbus_connection_close(connection);
        dbus_connection_unref(connection);
        return 1;
    }

    const char *app = "5DO";
    const char *reason = "Game running";
    if (!dbus_message_append_args(
            inhibit,
            DBUS_TYPE_STRING, &app,
            DBUS_TYPE_STRING, &reason,
            DBUS_TYPE_INVALID))
    {
        fprintf(stderr, "5do-display-inhibit: could not encode Inhibit call\n");
        dbus_message_unref(inhibit);
        dbus_connection_close(connection);
        dbus_connection_unref(connection);
        return 1;
    }

    DBusMessage *reply = dbus_connection_send_with_reply_and_block(
        connection,
        inhibit,
        -1,
        &error);
    dbus_message_unref(inhibit);
    if (reply == NULL)
    {
        fprintf(stderr, "5do-display-inhibit: Inhibit failed: %s\n",
            error.message != NULL ? error.message : "unknown error");
        dbus_error_free(&error);
        dbus_connection_close(connection);
        dbus_connection_unref(connection);
        return 1;
    }

    dbus_uint32_t cookie = 0;
    if (!dbus_message_get_args(
            reply,
            &error,
            DBUS_TYPE_UINT32, &cookie,
            DBUS_TYPE_INVALID))
    {
        fprintf(stderr, "5do-display-inhibit: Inhibit returned no cookie: %s\n",
            error.message != NULL ? error.message : "unknown error");
        dbus_error_free(&error);
        dbus_message_unref(reply);
        dbus_connection_close(connection);
        dbus_connection_unref(connection);
        return 1;
    }

    dbus_message_unref(reply);
    printf("%u\n", cookie);
    fflush(stdout);

    char line[16];
    (void)fgets(line, sizeof(line), stdin);

    DBusMessage *uninhibit = call_screensaver(connection, "UnInhibit");
    if (uninhibit != NULL)
    {
        if (dbus_message_append_args(
                uninhibit,
                DBUS_TYPE_UINT32, &cookie,
                DBUS_TYPE_INVALID))
        {
            DBusMessage *unreply = dbus_connection_send_with_reply_and_block(
                connection,
                uninhibit,
                -1,
                &error);
            if (unreply != NULL)
            {
                dbus_message_unref(unreply);
            }
            else
            {
                dbus_error_free(&error);
            }
        }

        dbus_message_unref(uninhibit);
    }

    dbus_connection_flush(connection);
    dbus_connection_close(connection);
    dbus_connection_unref(connection);
    return 0;
}
