import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appConfig } from '../../core/config/app-config';
import { ApiResponse, PagedResult } from '../../core/models/auth.models';
import {
  CreateEmployeeRequest,
  Department,
  Designation,
  Employee,
  UpdateEmployeeRequest,
} from './hr.models';

/** Query for a paged list. */
export interface PageQuery {
  pageNumber?: number;
  pageSize?: number;
  search?: string;
  sortBy?: string;
  sortDirection?: 'ascending' | 'descending';
  [extra: string]: string | number | undefined;
}

/**
 * The HR API, through the gateway. The bearer token is attached by authInterceptor and errors are
 * toasted by errorInterceptor, so callers deal only in data.
 */
@Injectable({ providedIn: 'root' })
export class HrService {
  private readonly http = inject(HttpClient);
  private readonly base = `${appConfig.apiBaseUrl}/api`;

  // ----- Departments -----
  getDepartments(query: PageQuery): Observable<PagedResult<Department>> {
    return this.paged<Department>('departments', query);
  }

  getDepartmentOptions(): Observable<Department[]> {
    return this.http
      .get<ApiResponse<Department[]>>(`${this.base}/departments/options`)
      .pipe(map((r) => r.data ?? []));
  }

  createDepartment(body: { name: string; code: string; head: string | null }): Observable<Department> {
    return this.http.post<ApiResponse<Department>>(`${this.base}/departments`, body).pipe(map((r) => r.data!));
  }

  updateDepartment(id: string, body: { name: string; code: string; head: string | null; isActive: boolean }): Observable<Department> {
    return this.http.put<ApiResponse<Department>>(`${this.base}/departments/${id}`, body).pipe(map((r) => r.data!));
  }

  deleteDepartment(id: string): Observable<void> {
    return this.http.delete<ApiResponse>(`${this.base}/departments/${id}`).pipe(map(() => void 0));
  }

  // ----- Designations -----
  getDesignationOptions(): Observable<Designation[]> {
    return this.http
      .get<ApiResponse<Designation[]>>(`${this.base}/designations/options`)
      .pipe(map((r) => r.data ?? []));
  }

  // ----- Employees -----
  getEmployees(query: PageQuery): Observable<PagedResult<Employee>> {
    return this.paged<Employee>('employees', query);
  }

  createEmployee(body: CreateEmployeeRequest): Observable<Employee> {
    return this.http.post<ApiResponse<Employee>>(`${this.base}/employees`, body).pipe(map((r) => r.data!));
  }

  updateEmployee(id: string, body: UpdateEmployeeRequest): Observable<Employee> {
    return this.http.put<ApiResponse<Employee>>(`${this.base}/employees/${id}`, body).pipe(map((r) => r.data!));
  }

  deleteEmployee(id: string): Observable<void> {
    return this.http.delete<ApiResponse>(`${this.base}/employees/${id}`).pipe(map(() => void 0));
  }

  private paged<T>(resource: string, query: PageQuery): Observable<PagedResult<T>> {
    let params = new HttpParams();
    for (const [key, value] of Object.entries(query)) {
      if (value !== undefined && value !== null && value !== '') {
        params = params.set(key, String(value));
      }
    }

    return this.http
      .get<ApiResponse<PagedResult<T>>>(`${this.base}/${resource}`, { params })
      .pipe(map((r) => r.data ?? emptyPage<T>(query)));
  }
}

function emptyPage<T>(query: PageQuery): PagedResult<T> {
  return {
    items: [],
    totalCount: 0,
    pageNumber: query.pageNumber ?? 1,
    pageSize: query.pageSize ?? 20,
    totalPages: 0,
    hasPreviousPage: false,
    hasNextPage: false,
  };
}
