import { registerLocaleData } from '@angular/common';
import localeEnIn from '@angular/common/locales/en-IN';
import localeEnInExtra from '@angular/common/locales/extra/en-IN';
import { bootstrapApplication } from '@angular/platform-browser';
import { App } from './app/app';
import { appConfig } from './app/app.config';

// -----------------------------------------------------------------------------------------
// This call is load-bearing, and it is easy to convince yourself it is not.
//
// Providing LOCALE_ID: 'en-IN' alone changes NOTHING about number formatting. Angular ships
// only en-US locale data in the bundle; the currency and decimal pipes fall back to it when the
// requested locale has not been registered, and they do so SILENTLY - no error, no warning.
//
// The symptom is ₹2,560,000 where the mockup says ₹25,60,000. Right digits, wrong commas, on
// every figure of every screen. Nobody notices until an accountant does.
//
// Measured before this call:  ₹2,560,000   (en-US grouping)
// Measured after:             ₹25,60,000   (en-IN lakh grouping)
//
// It must run before bootstrapApplication, because LOCALE_ID is resolved during bootstrap.
// The `extra` import supplies date-time symbols (day periods, "am"/"pm") that the date pipe
// needs for anything beyond a plain numeric format.
// -----------------------------------------------------------------------------------------
registerLocaleData(localeEnIn, 'en-IN', localeEnInExtra);

bootstrapApplication(App, appConfig).catch((err) => console.error(err));
