import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { JobApi } from './job-api';

describe('JobApi', () => {
  let api: JobApi;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    api = TestBed.inject(JobApi);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('posts the request to /jobs and returns the job ID', () => {
    let jobId = '';
    api.submit({ stepsFile: 'permit-steps.json', startPage: 'permit-form.html', variables: { State: 'FL' } })
      .subscribe(r => (jobId = r.jobId));

    const req = http.expectOne('/jobs');
    expect(req.request.method).toBe('POST');
    expect(req.request.body.variables).toEqual({ State: 'FL' });
    req.flush({ jobId: 'abc123', status: 'Queued' }, { status: 202, statusText: 'Accepted' });

    expect(jobId).toBe('abc123');
  });

  it('returns null while the job has no results yet (404)', () => {
    let result: unknown = 'not set';
    api.get('abc123').subscribe(r => (result = r));

    http.expectOne('/jobs/abc123')
      .flush({ message: 'No results yet.' }, { status: 404, statusText: 'Not Found' });

    expect(result).toBeNull();
  });

  it('passes other errors through', () => {
    let status = 0;
    api.get('abc123').subscribe({ error: e => (status = e.status) });

    http.expectOne('/jobs/abc123').flush('boom', { status: 500, statusText: 'Server Error' });

    expect(status).toBe(500);
  });
});