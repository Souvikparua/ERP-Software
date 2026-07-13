/** Mirrors the HR service DTOs. */

export interface Department {
  id: string;
  name: string;
  code: string;
  head: string | null;
  isActive: boolean;
  employeeCount: number;
  createdAtUtc: string;
}

export interface Designation {
  id: string;
  title: string;
  code: string;
  isActive: boolean;
}

export type EmploymentStatus = 'Active' | 'OnLeave' | 'Suspended' | 'Terminated';

export const EMPLOYMENT_STATUSES: EmploymentStatus[] = ['Active', 'OnLeave', 'Suspended', 'Terminated'];

export interface Employee {
  id: string;
  code: string;
  firstName: string;
  lastName: string;
  fullName: string;
  email: string;
  phone: string | null;
  departmentId: string;
  departmentName: string;
  designationId: string | null;
  designationTitle: string | null;
  joiningDate: string;
  salary: number;
  status: EmploymentStatus;
  photoUrl: string | null;
  userId: string | null;
  createdAtUtc: string;
}

export interface CreateEmployeeRequest {
  code: string;
  firstName: string;
  lastName: string;
  email: string;
  phone: string | null;
  departmentId: string;
  designationId: string | null;
  joiningDate: string;
  salary: number;
}

export interface UpdateEmployeeRequest {
  firstName: string;
  lastName: string;
  email: string;
  phone: string | null;
  departmentId: string;
  designationId: string | null;
  joiningDate: string;
  salary: number;
  status: EmploymentStatus;
}
