using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QQLightNotify
{
    /// <summary>
    /// Resolves notification IDs to their source app (AUMID / handler ID) using
    /// Windows' read-only notification index. On Windows 10, UserNotification.AppInfo
    /// throws NotImplementedException for Win32 apps (such as QQ) when the listener
    /// is used from an unpackaged .NET Framework desktop process. Notification text
    /// itself remains readable through UserNotificationListener; only AppInfo fails.
    /// Only ID + source app ID are read here — payload/content columns are untouched.
    /// </summary>
    public static class NotificationSourceIndex
    {
        public const string DatabaseOverrideVariable = "QQLIGHTNOTIFY_WPN_DB";

        public static string DatabasePath
        {
            get
            {
                string overridden = Environment.GetEnvironmentVariable(DatabaseOverrideVariable);
                if (!string.IsNullOrWhiteSpace(overridden)) return overridden;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Microsoft\Windows\Notifications\wpndatabase.db");
            }
        }

        /// <summary>
        /// Returns notification ID → handler PrimaryId (for QQ this is "QQ").
        /// Returns null if the index cannot be opened or read; callers then fall
        /// back to UserNotification.AppInfo.
        /// </summary>
        public static Dictionary<long, string> ReadAppIdsByNotificationId(string dbPath)
        {
            if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath)) return null;
            IntPtr db = IntPtr.Zero;
            IntPtr stmt = IntPtr.Zero;
            try
            {
                byte[] path = Encoding.UTF8.GetBytes(dbPath + "\0");
                // READONLY | NOMUTEX. The notification platform keeps the database
                // open in WAL mode; SQLite readers can still read it concurrently.
                int rc = sqlite3_open_v2(path, out db, 0x00008001, IntPtr.Zero);
                if (rc != 0) return null;

                const string query =
                    "SELECT n.Id, h.PrimaryId FROM Notification n " +
                    "JOIN NotificationHandler h ON h.RecordId = n.HandlerId " +
                    "WHERE n.Type = 'toast'";
                byte[] sql = Encoding.UTF8.GetBytes(query + "\0");
                rc = sqlite3_prepare_v2(db, sql, sql.Length, out stmt, IntPtr.Zero);
                if (rc != 0) return null;

                var map = new Dictionary<long, string>();
                while ((rc = sqlite3_step(stmt)) == 100) // SQLITE_ROW
                {
                    long id = sqlite3_column_int64(stmt, 0);
                    string primaryId = ReadUtf8Column(stmt, 1);
                    if (!string.IsNullOrEmpty(primaryId)) map[id] = primaryId;
                }
                if (rc != 101) return null; // SQLITE_DONE
                return map;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }

        private static string ReadUtf8Column(IntPtr stmt, int column)
        {
            IntPtr text = sqlite3_column_text(stmt, column);
            if (text == IntPtr.Zero) return null;
            int count = sqlite3_column_bytes(stmt, column);
            if (count <= 0) return "";
            byte[] buffer = new byte[count];
            Marshal.Copy(text, buffer, 0, count);
            return Encoding.UTF8.GetString(buffer);
        }

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int byteCount, out IntPtr stmt, IntPtr tail);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr stmt);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr stmt, int column);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr stmt, int column);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr stmt, int column);

        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr stmt);
    }
}
