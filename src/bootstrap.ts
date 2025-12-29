import { appConfig } from './app/app.config';

import { bootstrapApplication } from '@angular/platform-browser';

import { AIBridgeComponent } from './app/aibridge/aibridge.component';
import { environment } from './environments/environment';
import { enableProdMode } from '@angular/core';

if (environment.production) {
  enableProdMode();
}

bootstrapApplication(AIBridgeComponent, appConfig);
