using System;

namespace PobOverlay
{
    // Las actualizaciones manuales también reinician el plazo. Un fallo de acceso
    // requiere una importación manual antes de reanudar las solicitudes.
    sealed class SyncSchedule
    {
        public DateTime Due { get; private set; }
        public bool LoginRequired { get; private set; }
        int failures;

        public void Schedule(DateTime now, int minutes, bool error = false, bool login = false)
        {
            LoginRequired = login;
            failures = error ? Math.Min(failures + 1, 3) : 0;
            Due = now.AddMinutes(Math.Min(60, Interval(minutes) * (1 << failures)));
        }

        public static int Interval(int n) => n == 0 || n == 5 || n == 10 || n == 20 ? n : 10;
        public bool Ready(DateTime now, int minutes, bool active, bool busy) =>
            active && !busy && minutes != 0 && !LoginRequired && now >= Due;
    }
}
