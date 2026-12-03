import { provideHttpClient } from '@angular/common/http';
import { bootstrapApplication } from '@angular/platform-browser';
import { ReservationsApp } from './app/app.component';

bootstrapApplication(ReservationsApp, { providers: [provideHttpClient()] })
  .catch(error => console.error(error));
