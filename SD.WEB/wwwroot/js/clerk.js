"use strict";

import { storage, interop } from "./utils.js";

async function importClerkLocalization(language, moduleUrl, exportName) {
    try {
        return (await import(moduleUrl))[exportName];
    } catch (cause) {
        const error = new Error(`Failed to import Clerk localization module for "${language}": ${moduleUrl}`);
        error.name = "ClerkLocalizationImportError";
        error.cause = cause;
        error.moduleUrl = moduleUrl;
        error.language = language;
        throw error;
    }
}

async function getClerkLocalization(language) {
    switch (language) {
        case "pt":
            return importClerkLocalization(language, "https://cdn.jsdelivr.net/npm/@clerk/localizations/pt-BR/+esm", "ptBR");

        case "es":
            return importClerkLocalization(language, "https://cdn.jsdelivr.net/npm/@clerk/localizations/es-ES/+esm", "esES");

        case "fr":
            return importClerkLocalization(language, "https://cdn.jsdelivr.net/npm/@clerk/localizations/fr-FR/+esm", "frFR");

        case "de":
            return importClerkLocalization(language, "https://cdn.jsdelivr.net/npm/@clerk/localizations/de-DE/+esm", "deDE");

        case "it":
            return importClerkLocalization(language, "https://cdn.jsdelivr.net/npm/@clerk/localizations/it-IT/+esm", "itIT");

        default:
            return undefined;
    }
}

let authReadyResolve;
const authReadyPromise = new Promise((resolve) => {
    authReadyResolve = resolve;
});

async function ensureAuthReady() {
    await authReadyPromise;

    if (!window.clerk) {
        throw new Error("Error loading authentication module");
    }

    return window.clerk;
}

let clerkLoadPromise;

function loadClerkScript() {
    if (clerkLoadPromise) {
        return clerkLoadPromise;
    }

    const loadPromise = new Promise((resolve, reject) => {
        const isLocalhost = window.location.hostname === "localhost";
        const isDev = location.hostname.includes("develop");

        const publishableKey = isLocalhost || isDev ? window.appConfig?.clerkConfig.devPk : window.appConfig?.clerkConfig.prdPk;

        const script = document.createElement("script");

        script.crossOrigin = "anonymous";
        script.type = "text/javascript";
        script.src = "https://accounts.streamingdiscovery.com/npm/@clerk/clerk-js@6/dist/clerk.browser.js";

        script.dataset.clerkPublishableKey = publishableKey;

        script.onload = () => {
            if (!window.Clerk) {
                reject(new Error("ClerkJS loaded but window.Clerk is undefined."));
                return;
            }

            resolve(window.Clerk);
        };

        script.onerror = (event) => {
            const error = new Error("Failed to load ClerkJS.");
            error.name = "ClerkScriptLoadError";

            try {
                Sentry.withScope((scope) => {
                    scope.setContext("clerk_script_load", {
                        scriptUrl: script.src,
                        pageOrigin: window.location.origin,
                        online: navigator.onLine,
                        publishableKeyConfigured: Boolean(publishableKey),
                        eventType: event.type,
                        eventIsTrusted: event.isTrusted,
                        visibilityState: document.visibilityState,
                        userAgent: navigator.userAgent,
                    });
                    Sentry.captureException(error);
                });
            } catch {
                // Ignore Sentry reporting errors.
            }

            reject(error);
        };

        document.head.appendChild(script);
    });

    clerkLoadPromise = loadPromise.catch((error) => {
        clerkLoadPromise = undefined;
        throw error;
    });

    return clerkLoadPromise;
}

async function initAuth() {
    if (window.appConfig?.isBot === true) return;
    if (window.appConfig?.blazorSupported !== true) return;

    const appLanguage = storage.getLocalStorage("app-language");
    const browserLanguage = (navigator.language || "en").split("-")[0];
    const localization = await getClerkLocalization(appLanguage ?? browserLanguage);

    const Clerk = await loadClerkScript();

    await Clerk.load({
        ui: {
            ClerkUI: window.__internal_ClerkUICtor
        },
        localization,
    });

    window.clerk = Clerk;

    setupAuthListener(Clerk);

    authReadyResolve(); // Any call to ensureAuthReady will now proceed.
}

if (window.appConfig?.isBot === false) {
    setTimeout(async () => {
        try {
            await initAuth();
        } catch (err) {
            try {
                Sentry.withScope((scope) => {
                    if (err?.moduleUrl) {
                        scope.setContext("clerk_init_auth", {
                            url: err.moduleUrl,
                            language: err.language,
                            online: navigator.onLine,
                            userAgent: navigator.userAgent,
                        });
                    }
                    Sentry.captureException(err);
                });
            } catch {
                // Ignore Sentry reporting errors.
            }
            authReadyResolve();
        }
    }, 0);
} else {
    authReadyResolve();
}

async function identifyUserJot(clerkToken) {
    if (!window.uj?.identify) return;

    try {
        const response = await fetch(`${window.appConfig?.baseApiUrl ?? ""}/api/public/userjot/identity`, {
            method: "POST",
            headers: {
                "X-Clerk-Token": `Bearer ${clerkToken}`,
                "X-App-Version": window.appVersion,
            },
        });

        if (!response.ok) {
            throw new Error(`Failed to get UserJot signed identity: ${response.status}`);
        }

        const { token } = await response.json();
        const result = await window.uj.identify({
            token: token,
            user: {
                traits: {
                    platform: storage.getLocalStorage("platform") ?? "unknown",
                    app_version: storage.getLocalStorage("app-version") ?? "unknown",
                }
            }
        });
    } catch (error) {
        // Ignore errors.
    }
}

function setupAuthListener(clerk) {
    clerk.addListener(async ({ session, user }) => {
        const authProvider = storage.getLocalStorage("auth");
        if (authProvider !== "clerk") return;

        window.isAuthenticated = !!user;

        const token = session ? await session.getToken() : null;

        setTimeout(async () => {
            if (user && token) {
                await identifyUserJot(token);
            } else if (!user && window.uj?.logout) {
                try {
                    await window.uj.logout();
                } catch (error) {
                    // Ignore errors.
                }
            }
        }, 5000);

        await interop.invokeDotNetWhenReady("SD.WEB", "ClerkAuthChanged", token);
    });
}

export const authentication = {
    async signIn() {
        try {
            storage.setLocalStorage("auth", "clerk");
            const clerk = await ensureAuthReady();
            clerk.openSignIn({ withSignUp: true });
        } catch (error) {
            Sentry.captureException(error);
            throw error.message;
        }
    },
    async signOut() {
        try {
            const clerk = await ensureAuthReady();
            await clerk.signOut();
        } catch (error) {
            Sentry.captureException(error);
            throw error.message;
        }
    },
    async accountPopup() {
        try {
            const clerk = await ensureAuthReady();
            clerk.openUserProfile();
        } catch (error) {
            Sentry.captureException(error);
            throw error.message;
        }
    }
};