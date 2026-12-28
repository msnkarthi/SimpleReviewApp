import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Home } from './home';

describe('Home', () => {
  let fixture: ComponentFixture<Home>;
  let http: HttpTestingController;

  const text = () => (fixture.nativeElement as HTMLElement).textContent;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(Home);
    fixture.detectChanges();
  });

  afterEach(() => http.verify());

  it('shows that it is connecting, then connected', async () => {
    expect(text()).toContain('Connecting to the API');

    http.expectOne('/api/v1/status').flush({ status: 'ok', serverTime: '2026-01-01T00:00:00Z' });
    await fixture.whenStable();

    expect(text()).toContain('The API is connected.');
  });

  it('offers a retry when the API fails', async () => {
    http.expectOne('/api/v1/status').flush(null, { status: 503, statusText: 'Unavailable' });
    await fixture.whenStable();
    expect(text()).toContain("The API can't be reached.");

    (fixture.nativeElement as HTMLElement).querySelector('button')?.click();
    fixture.detectChanges();
    http.expectOne('/api/v1/status').flush({ status: 'ok', serverTime: '2026-01-01T00:00:00Z' });
    await fixture.whenStable();

    expect(text()).toContain('The API is connected.');
  });
});
