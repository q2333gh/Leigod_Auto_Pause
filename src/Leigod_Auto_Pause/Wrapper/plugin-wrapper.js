"use strict";

const MIN_TIMEOUT_MS = 1000;
const MAX_TIMEOUT_MS = 86400000;

function validateTimeoutMs(value) {
  if (value === null || value === undefined || value === "") {
    return null;
  }
  const n = Number(value);
  if (!Number.isFinite(n) || !Number.isInteger(n)) {
    return null;
  }
  if (n < MIN_TIMEOUT_MS || n > MAX_TIMEOUT_MS) {
    return null;
  }
  return n;
}

function normalizeConfig(raw) {
  if (!raw || typeof raw !== "object") {
    return { graceTimeoutMs: null, startupWaitTimeoutMs: null };
  }
  return {
    graceTimeoutMs: validateTimeoutMs(raw.graceTimeoutMs),
    startupWaitTimeoutMs: validateTimeoutMs(raw.startupWaitTimeoutMs),
  };
}

function isLocalStorageGetFor(code, key) {
  if (typeof code !== "string") {
    return false;
  }
  const t = code.trim().replace(/;+\s*$/, "").trim();
  return (
    t === "localStorage.getItem('" + key + "')" ||
    t === 'localStorage.getItem("' + key + '")'
  );
}

function buildPrimeAndReturnScript(key, valueStr) {
  const k = JSON.stringify(key);
  const v = JSON.stringify(valueStr);
  return (
    "(function(){var v=" +
    v +
    ";try{localStorage.setItem(" +
    k +
    ",v);}catch(e){}return v;})()"
  );
}

function appendMonitorLog(logFile, message) {
  try {
    const fs = require("fs");
    const line =
      "[" + new Date().toISOString() + "] " + message + "\n---------------------------------------\n";
    fs.appendFileSync(logFile, line);
  } catch (e) {
    // Logging must never break plugin startup.
  }
}

function startWrapper() {
  const path = require("path");
  const fs = require("fs");
  const { app } = require("electron");

  const appDataDir = app.getPath("appData");
  const configFile =
    process.env.LEIGOD_PAUSE_CONFIG_PATH ||
    path.join(appDataDir, "LeigodPatcher", "plugin-config.json");
  const monitorLog = path.join(app.getPath("userData"), "leigod_Monitor_log.txt");
  const fallbackLog = path.join(appDataDir, "LeigodPatcher", "plugin-wrapper.log");

  let config = { graceTimeoutMs: null, startupWaitTimeoutMs: null };
  let loadNote = "";
  try {
    if (fs.existsSync(configFile)) {
      config = normalizeConfig(JSON.parse(fs.readFileSync(configFile, "utf8")));
    } else {
      loadNote = "config file missing, using UI/default settings";
    }
  } catch (e) {
    loadNote = "config parse error, fallback to default: " + (e && e.message ? e.message : String(e));
  }

  function primeLocalStorage(wc, key, valMs) {
    try {
      if (valMs === null || valMs === undefined) {
        return;
      }
      const script =
        "(function(){try{localStorage.setItem(" +
        JSON.stringify(key) +
        ", " +
        JSON.stringify(String(valMs)) +
        ");}catch(e){}})()";
      Promise.resolve(wc.executeJavaScript(script)).catch(function () {});
    } catch (e) {}
  }

  function patchWebContents(wc) {
    try {
      if (!wc || wc.__leigodTimeoutConfigPatched) {
        return;
      }
      Object.defineProperty(wc, "__leigodTimeoutConfigPatched", {
        value: true,
        enumerable: false,
      });
      const origExec = wc.executeJavaScript.bind(wc);
      wc.executeJavaScript = function (code, ...rest) {
        try {
          if (
            config.graceTimeoutMs !== null &&
            isLocalStorageGetFor(code, "leigod_grace_time")
          ) {
            const val = String(config.graceTimeoutMs);
            return Promise.resolve(
              origExec(buildPrimeAndReturnScript("leigod_grace_time", val), ...rest),
            ).then(
              function () {
                return val;
              },
              function () {
                return val;
              },
            );
          }
          if (
            config.startupWaitTimeoutMs !== null &&
            isLocalStorageGetFor(code, "leigod_startup_time")
          ) {
            const val = String(config.startupWaitTimeoutMs);
            return Promise.resolve(
              origExec(
                buildPrimeAndReturnScript("leigod_startup_time", val),
                ...rest,
              ),
            ).then(
              function () {
                return val;
              },
              function () {
                return val;
              },
            );
          }
        } catch (e) {}
        return origExec(code, ...rest);
      };

      wc.on("dom-ready", function () {
        try {
          const url = wc.getURL() || "";
          if (url.startsWith("file:")) {
            primeLocalStorage(wc, "leigod_grace_time", config.graceTimeoutMs);
            primeLocalStorage(
              wc,
              "leigod_startup_time",
              config.startupWaitTimeoutMs,
            );
          }
        } catch (e) {}
      });
    } catch (e) {}
  }

  try {
    app.on("browser-window-created", function (event, win) {
      try {
        patchWebContents(win.webContents);
      } catch (e) {}
    });
  } catch (e) {}

  // Always load upstream plugin script unchanged so existing features stay identical.
  require("./plugin-upstream.js");

  const statusMsg =
    "[Config] wrapper active; config=" +
    configFile +
    "; graceTimeoutMs=" +
    (config.graceTimeoutMs === null ? "default" : config.graceTimeoutMs) +
    "; startupWaitTimeoutMs=" +
    (config.startupWaitTimeoutMs === null ? "default" : config.startupWaitTimeoutMs) +
    (loadNote ? "; note=" + loadNote : "");
  appendMonitorLog(monitorLog, statusMsg);
  appendMonitorLog(fallbackLog, statusMsg);
}

if (
  typeof process !== "undefined" &&
  process.versions &&
  process.versions.electron &&
  !process.env.LEIGOD_WRAPPER_NO_AUTOLOAD
) {
  startWrapper();
}

module.exports = {
  MIN_TIMEOUT_MS,
  MAX_TIMEOUT_MS,
  validateTimeoutMs,
  normalizeConfig,
  isLocalStorageGetFor,
  buildPrimeAndReturnScript,
  startWrapper,
};
