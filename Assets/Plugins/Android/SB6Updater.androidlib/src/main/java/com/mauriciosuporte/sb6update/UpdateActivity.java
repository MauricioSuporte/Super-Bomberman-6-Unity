package com.mauriciosuporte.sb6update;

import android.app.Activity;
import android.content.BroadcastReceiver;
import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.Build;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;
import android.provider.Settings;
import android.util.Log;

import java.io.File;
import java.io.FileNotFoundException;
import java.util.List;
import java.util.regex.Pattern;

/** Hands the verified download to the Android package installer. */
public final class UpdateActivity {
    private static final String APK_NAME = "SB6-update.apk";
    private static final String APK_PREFIX = "SB6-update-";
    private static final String APK_TYPE = "application/vnd.android.package-archive";
    private static final Pattern MANAGED_DOWNLOAD = Pattern.compile(APK_PREFIX + "[0-9]+\\.apk");

    private UpdateActivity() {}

    public static String downloadPath(Activity game) {
        File apk = apkFile(game);
        removeObsoleteDownloads(apk.getParentFile(), apk.getName());
        return apk.getAbsolutePath();
    }

    public static boolean install(Activity game) {
        if (!game.getPackageManager().canRequestPackageInstalls()) {
            game.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:" + game.getPackageName())));
            return false;
        }
        if (!apkFile(game).isFile()) {
            throw new IllegalStateException("Verified update file is missing");
        }

        Intent install = new Intent(Intent.ACTION_VIEW)
                .setDataAndType(apkUri(game), APK_TYPE)
                .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        // A third-party APK viewer can register the same intent filter.
        List<ResolveInfo> installers = game.getPackageManager().queryIntentActivities(install,
                PackageManager.MATCH_DEFAULT_ONLY | PackageManager.MATCH_SYSTEM_ONLY);
        if (installers.isEmpty()) {
            throw new IllegalStateException("Android system package installer is unavailable");
        }
        ResolveInfo installer = installers.get(0);
        install.setClassName(installer.activityInfo.packageName, installer.activityInfo.name);
        game.startActivity(install);
        return true;
    }

    private static File apkFile(Context context) {
        PackageManager manager = context.getPackageManager();
        String packageName = context.getPackageName();
        try {
            PackageInfo installed = Build.VERSION.SDK_INT >= 33
                    ? manager.getPackageInfo(packageName, PackageManager.PackageInfoFlags.of(0))
                    : manager.getPackageInfo(packageName, 0);
            // A download belongs to the installation that requested it.
            String name = APK_PREFIX + installed.lastUpdateTime + ".apk";
            return new File(context.getCacheDir(), name);
        } catch (PackageManager.NameNotFoundException error) {
            throw new IllegalStateException("Could not identify the installed game", error);
        }
    }

    static void removeObsoleteDownloads(File cache, String currentName) {
        File[] downloads = cache.listFiles((directory, name) ->
                !currentName.equals(name) && (APK_NAME.equals(name) || MANAGED_DOWNLOAD.matcher(name).matches()));
        if (downloads == null) return;
        for (File download : downloads) {
            if (download.isFile() && !download.delete()) {
                Log.w("SB6Updater", "Could not remove an obsolete update download");
            }
        }
    }

    private static Uri apkUri(Context context) {
        return new Uri.Builder().scheme("content")
                .authority(context.getPackageName() + ".sb6update")
                .appendPath(apkFile(context).getName()).build();
    }

    public static final class CleanupReceiver extends BroadcastReceiver {
        @Override public void onReceive(Context context, Intent intent) {
            if (!Intent.ACTION_MY_PACKAGE_REPLACED.equals(intent.getAction())) return;
            File current = apkFile(context);
            removeObsoleteDownloads(current.getParentFile(), current.getName());
        }
    }

    /** Exposes only the cached update file to the temporary read grant. */
    public static final class ApkProvider extends ContentProvider {
        @Override public boolean onCreate() { return true; }

        @Override public String getType(Uri uri) {
            return apkUri(getContext()).equals(uri) ? APK_TYPE : null;
        }

        @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
            if (!"r".equals(mode) || !apkUri(getContext()).equals(uri)) {
                throw new FileNotFoundException("Invalid update file request");
            }
            return ParcelFileDescriptor.open(apkFile(getContext()), ParcelFileDescriptor.MODE_READ_ONLY);
        }

        @Override public Cursor query(Uri uri, String[] projection, String selection,
                                      String[] selectionArgs, String sortOrder) {
            if (!apkUri(getContext()).equals(uri)) return null;
            String[] columns = projection == null
                    ? new String[] { OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE } : projection;
            MatrixCursor cursor = new MatrixCursor(columns, 1);
            File apk = apkFile(getContext());
            if (!apk.isFile()) return cursor;
            Object[] values = new Object[columns.length];
            for (int i = 0; i < columns.length; i++) {
                if (OpenableColumns.DISPLAY_NAME.equals(columns[i])) values[i] = APK_NAME;
                if (OpenableColumns.SIZE.equals(columns[i])) values[i] = apk.length();
            }
            cursor.addRow(values);
            return cursor;
        }

        @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
        @Override public int update(Uri uri, ContentValues values, String where, String[] args) { throw new UnsupportedOperationException(); }
        @Override public int delete(Uri uri, String where, String[] args) { throw new UnsupportedOperationException(); }
    }
}
