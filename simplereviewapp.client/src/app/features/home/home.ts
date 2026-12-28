import { httpResource } from '@angular/common/http';
import { Component } from '@angular/core';

interface ApiStatus {
  status: string;
  serverTime: string;
}

/** Placeholder until phase 1. It proves that the browser, proxy and API are connected. */
@Component({
  selector: 'app-home',
  templateUrl: './home.html',
})
export class Home {
  protected readonly api = httpResource<ApiStatus>(() => '/api/v1/status');
}
