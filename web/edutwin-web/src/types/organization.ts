import type { Meta, UserStatus } from "./auth";

export interface AccountContactFields {
  email: string | null;
  phone: string | null;
  dateOfBirth: string | null;
}

export interface TeacherDto {
  dateOfBirth?: string | null;
  email?: string | null;
  phone?: string | null;
  teacherId: string;
  username: string;
  displayName: string;
  department: string | null;
  subjectId: string | null;
  status: UserStatus;
  classCount: number;
  rowVersion: string;
  userRowVersion: string;
}

export interface CreateTeacherRequest {
  username: string;
  temporaryPassword: string;
  displayName: string;
  subjectId: string;
}

export interface UpdateTeacherRequest {
  contact?: AccountContactFields;
  displayName?: string;
  subjectId: string;
  status?: UserStatus;
  rowVersion: string;
}

export interface UpdateStudentRequest {
  contact?: AccountContactFields;
  fullName?: string;
  gradeLevel?: number;
  status?: UserStatus;
  rowVersion: string;
}

export interface StudentSubjectGoalDto {
  goalId: string;
  studentId: string;
  subjectId: string;
  targetScore: number;
  remainingDays: number;
  currentPredictedScore: number;
  riskScore: number;
  rowVersion: string;
}

export interface UpsertStudentSubjectGoalRequest {
  targetScore: number;
  remainingDays: number;
  rowVersion?: string;
}

export interface StudentSubjectGoalResponse {
  data: StudentSubjectGoalDto;
  meta: Meta;
}

export interface StudentSubjectGoalListResponse {
  data: StudentSubjectGoalDto[];
  meta: Meta;
}


export interface StudentDetailDto {
  studentId: string;
  username: string;
  fullName: string;
  gradeLevel: number;
  status: UserStatus;
  activeClassCount: number;
  rowVersion: string;
  classes: ClassDto[];
  subjectGoals: StudentSubjectGoalDto[];
}

export interface StudentDetailResponse {
  data: StudentDetailDto;
  meta: Meta;
}

export interface ResetAccountPasswordRequest {
  newPassword: string;
  expectedUserRowVersion: string;
  reason: string;
}

export interface ResetAccountPasswordData {
  targetUserId: string;
  newRowVersion: string;
}

export interface ResetAccountPasswordResponse {
  data: ResetAccountPasswordData;
  meta: Meta;
}

export interface PagedMeta {
  page: number;
  pageSize: number;
  totalItems: number;
  totalPages: number;
  traceId: string;
  timestamp: string;
}

export interface TeacherListResponse {
  data: TeacherDto[];
  meta: PagedMeta;
}

export interface TeacherListParams {
  subjectId?: string;
  page: number;
  pageSize: number;
  search?: string;
  status?: UserStatus;
}

export interface SubjectDto {
  activeClassCount?: number;
  subjectId: string;
  subjectCode: string;
  subjectName: string;
  readonly name?: string;
  readonly code?: string;
  description: string | null;
  isActive: boolean;
  rowVersion: string;
}

export interface SubjectListResponse {
  data: SubjectDto[];
  meta: Meta;
}

export interface SubjectResponse {
  data: SubjectDto;
  meta: Meta;
}

export interface CreateSubjectRequest {
  subjectCode?: string;
  subjectName: string;
  description?: string | null;
}

export interface UpdateSubjectRequest {
  subjectCode: string;
  subjectName: string;
  description?: string | null;
  isActive: boolean;
  rowVersion: string;
}

export type ClassStatus = "Active" | "Archived";

export interface ClassSubjectDto {
  subjectId: string;
  subjectName: string;
}

export interface ClassTeacherDto {
  teacherId: string;
  displayName: string;
}

export interface ClassDto {
  classId: string;
  learningScope?: "Current" | "History";
  className: string;
  academicYear: string;
  gradeLevel?: number | null;
  subject: ClassSubjectDto;
  teacher: ClassTeacherDto;
  studentCount: number;
  status: ClassStatus;
  rowVersion: string;
}

export interface ClassListResponse {
  data: ClassDto[];
  meta: PagedMeta;
}

export interface ClassListParams {
  page: number;
  pageSize: number;
  teacherId?: string;
  subjectId?: string;
  gradeLevel?: number;
  status?: ClassStatus;
  search?: string;
}

export interface CreateClassRequest {
  className: string;
  academicYear: string;
  subjectId: string;
  teacherId: string;
  gradeLevel?: number | null;
}

export interface UpdateClassRequest {
  className: string;
  teacherId: string;
  status: ClassStatus;
  gradeLevel?: number | null;
  rowVersion: string;
  lifecycleReason?: string;
}

export interface AddStudentsToClassRequest {
  studentIds: string[];
  allowGradeMismatch?: boolean;
  gradeMismatchReason?: string;
}

export interface AddStudentsToClassData {
  classId: string;
  addedCount: number;
  alreadyMemberCount: number;
}

export interface AddStudentsToClassResponse {
  data: AddStudentsToClassData;
  meta: Meta;
}

export interface ClassStudentListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  status?: string;
}

export interface CandidateStudentListParams {
  page?: number;
  pageSize?: number;
  search?: string;
  includeOtherGrades?: boolean;
}

export interface ClassResponse {
  data: ClassDto;
  meta: Meta;
}

export interface StudentDto {
  dateOfBirth?: string | null;
  email?: string | null;
  phone?: string | null;
  studentId: string;
  username: string;
  fullName: string;
  gradeLevel: number;
  status: UserStatus;
  activeClassCount: number;
  rowVersion: string;
  userRowVersion: string;
}

export interface StudentListParams {
  page: number;
  pageSize: number;
  search?: string;
  status?: UserStatus;
  gradeLevel?: number;
  classId?: string;
}

export interface StudentListResponse {
  data: StudentDto[];
  meta: PagedMeta;
}

export interface StudentResponse {
  data: StudentDto;
  meta: Meta;
}

export interface CreateStudentRequest {
  username: string;
  temporaryPassword: string;
  fullName: string;
  gradeLevel: number;
  classIds: string[];
}

export interface CenterProfileDto {
  centerId: string;
  centerCode: string;
  centerName: string;
  status: string;
  timezone: string;
  rowVersion: string;
}

export interface CenterProfileResponse {
  data: CenterProfileDto;
  meta: Meta;
}

export interface UpdateCenterProfileRequest {
  centerName: string;
  timezone: string;
  rowVersion: string;
}

export interface TeacherStudentNoteDto {
  noteId: string;
  teacherId: string;
  teacherName?: string | null;
  studentId: string;
  studentName?: string | null;
  content: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
}

export interface CreateTeacherStudentNoteRequest {
  studentId: string;
  content: string;
}

export interface UpdateTeacherStudentNoteRequest {
  content: string;
  rowVersion?: string;
}

export interface UpsertTeacherStudentNoteRequest {
  content: string;
  rowVersion?: string;
}

export interface TeacherStudentNoteResponse {
  data: TeacherStudentNoteDto;
  meta: Meta;
}

export interface TeacherStudentNoteListResponse {
  data: TeacherStudentNoteDto[];
  meta: PagedMeta;
}

export interface TeacherStudentNoteListParams {
  studentId?: string;
  teacherId?: string;
  page?: number;
  pageSize?: number;
}

