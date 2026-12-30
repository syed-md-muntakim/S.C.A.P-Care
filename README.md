# S.C.A.P-Care
Smart Clinic Appointment &amp; Patient Care System

---
# Open http://smart-clinic.flyasp.net/ in your browser...
---

## Introduction
Smart Clinic Appointment &amp; Patient Care System is a standalone web application for a single clinic. It replaces paper registers and manual queues with one system for appointments, queues, patient records, billing and inventory. It runs in the browser, needs no installation, and relies only on a few external services: online payment (Stripe test mode) and email/SMS reminders. It makes the work of clinics and the experience of patients easier and more efficient. Primary users of this system include administrators, doctors, receptionists, and patients. Patients can create an account, look for a doctor, make an appointment, or reschedule appointments and have telemedicine when needed. Doctors can also work with the schedules, maintain electronic health records, and generate prescriptions online. Administrators and receptionists are involved in managing appointments and patient queues, as well as working with inventory of medications, availability of beds and cabins, laboratory testing, billing clients, and receiving payments. It is important to note that this system can send automated appointment reminders, collect feedback and generate reports.

---

## 👨🏻‍💻 Developers

| Student ID | Name |
|---|---|
| 23101020 | Saima Afroze |
| 22299456 | Syed Md. Muntakim |
| 21301158 | Abu Sadat Md. Istihad Bari |
| 24341189 |Tashfiq Ahsan |

---

## Class Diagram
<img width="1023" height="807" alt="image" src="https://github.com/user-attachments/assets/57ba16b4-a9de-48da-b880-f38acbed67fe" />

---

## MVC architecture Diagram
<img width="324" height="244" alt="image" src="https://github.com/user-attachments/assets/0c4181de-86cb-4b3a-9e96-7999ed74217e" />

---

## Test:
Feature | Test steps | Expected result |
|---|---|---|
| Appointment booking | As a patient, book a doctor's slot. Then try to book the same slot again. | The first booking succeeds. The second is rejected as already taken. |
| Email/SMS reminders | Book an appointment and set the reminder time close to now. Wait for the reminder run. | The reminder email is sent to the patient and logged as sent. |
| Online payment (Stripe) | Open an unpaid bill and click Pay. Use test card 4242 4242 4242 4242. | Stripe shows the same BDT amount as the bill. After payment the bill is marked Paid. |
| E-prescription with drug-interaction warning | As a doctor, prescribe two interacting drugs, such as warfarin and aspirin. | A warning appears before saving, and the prescription is saved with the doctor's confirmation. |

---------------------------------------------------------------------------------
