# QuestionnaireResponse test bodies (no DTR app needed)

Base URL (local): http://localhost:5100/fhir/r4
Header: Content-Type: application/fhir+json
Test data: mock EHR ids (pat-1, pat-2, ord-1-hd, ord-1-retacrit, ord-2-training, cov-1, prac-1).

| File | Call | Expected |
|---|---|---|
| 01_POST_service_order_in_progress.json | POST /QuestionnaireResponse | 201, new id in body + Location; OrderID=ord-1-hd, CoverageID=cov-1 |
| 02_POST_medication_order_completed.json | POST /QuestionnaireResponse | 201; OrderID=ord-1-retacrit; QuestionnaireURL without "\|1.0" |
| 03_POST_minimal_required_only.json | POST /QuestionnaireResponse | 201; OrderID, CoverageID, QuestionnaireURL = null |
| 04_POST_no_coverage_in_context.json | POST /QuestionnaireResponse | 201; OrderID=ord-2-training, CoverageID = null |
| 05_PUT_qr-test-hd-001_first_save_in_progress.json | PUT /QuestionnaireResponse/qr-test-hd-001 | 201 first time (200 if it already exists) |
| 06_PUT_qr-test-hd-001_update_completed.json | PUT /QuestionnaireResponse/qr-test-hd-001 | 200; status completed, more answers |
| 07_PUT_qr-test-hd-001_update_amended.json | PUT /QuestionnaireResponse/qr-test-hd-001 | 200; status amended, sessions 3 -> 4 |
| — | GET /QuestionnaireResponse/qr-test-hd-001 | 200; body = last saved form |
| — | GET /QuestionnaireResponse/does-not-exist | 404 OperationOutcome |
| 08_ERR_POST_missing_subject.json | POST /QuestionnaireResponse | 400 (subject must reference a Patient) |
| 09_ERR_POST_subject_not_patient.json | POST /QuestionnaireResponse | 400 |
| 10_ERR_POST_wrong_resourceType.json | POST /QuestionnaireResponse | 400 (resourceType) |
| 11_ERR_PUT_qr-test-hd-001_id_mismatch.json | PUT /QuestionnaireResponse/qr-test-hd-001 | 400 (body id != URL id) |

To update a form created with POST, take the id from the 201 response, put it in the body "id"
(or leave "id" out) and send PUT /QuestionnaireResponse/{that id}.
